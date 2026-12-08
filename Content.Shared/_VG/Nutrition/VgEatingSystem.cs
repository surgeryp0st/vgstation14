using Content.Shared._VG.Popups;
using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Database;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Systems;
using Content.Shared.Inventory;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Nutrition;

/// <summary>
///     vg13 eating, drinking and pill swallowing for vg mobs (snacks.dm attack(), can_consume(), consume() and
///     after_consume(); drinks.dm attack(); reagent_containers.dm imbibe(); pill.dm try_feed()). It answers SS14's
///     <see cref="AttemptIngestEvent"/> before <see cref="IngestionSystem"/> does, so everything that asks a mob to
///     ingest something (using it in hand, clicking a mob with it, the Eat verb) ends up here. SS14's
///     <see cref="EdibleComponent"/> stays the data, and SS14's ingestion events are still raised for what listens to
///     them. Runs on the server; the client only says the click is handled.
/// </summary>
public sealed class VgEatingSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private FlavorProfileSystem _flavors = default!;
    [Dependency] private ForensicsSystem _forensics = default!;
    [Dependency] private IngestionSystem _ingestion = default!;
    [Dependency] private ReactiveSystem _reaction = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgIngestionSystem _vgIngestion = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    private static readonly ProtoId<ReagentPrototype> Nutriment = "Nutriment";

    public static readonly SoundSpecifier EatSound = new SoundPathSpecifier("/Audio/_VG/Items/eatfood.ogg");
    public static readonly SoundSpecifier DrinkSound = new SoundPathSpecifier("/Audio/_VG/Items/drink.ogg");

    /// <summary>vg13 do_mob()'s default delay.</summary>
    private static readonly TimeSpan FeedTime = TimeSpan.FromSeconds(3);

    /// <summary>vg13 eatverb: what a snack without one of its own picks from.</summary>
    private static readonly string[] EatVerbs = ["bite", "chew", "nibble", "gnaw", "gobble", "chomp"];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgNutritionComponent, AttemptIngestEvent>(OnAttemptIngest, before: [typeof(IngestionSystem)]);
        SubscribeLocalEvent<VgNutritionComponent, VgFeedDoAfterEvent>(OnFeedDoAfter);
    }

    private void OnAttemptIngest(Entity<VgNutritionComponent> ent, ref AttemptIngestEvent args)
    {
        if (args.Handled || !TryComp<EdibleComponent>(args.Ingested, out var edible))
            return;

        if (!_vgIngestion.IsDigestible(args.Ingested))
        {
            if (args.Ingest && _net.IsServer)
            {
                _popup.Self(args.User,
                    args.User == ent.Owner
                        ? Loc.GetString("ingestion-cant-digest", ("entity", args.Ingested))
                        : Loc.GetString("ingestion-cant-digest-other", ("target", ent.Owner), ("entity", args.Ingested)),
                    null);
            }

            return;
        }

        args.Handled = true;
        if (args.Ingest && _net.IsServer)
            TryConsume(args.User, ent, (args.Ingested, edible));
    }

    /// <summary>
    ///     vg13 attack(): <paramref name="user"/> eats <paramref name="food"/>, or feeds it to someone else.
    /// </summary>
    public void TryConsume(EntityUid user, Entity<VgNutritionComponent> eater, Entity<EdibleComponent> food)
    {
        if (!CanConsume(user, eater, food, out var solution))
            return;

        var kind = Kind(food);
        if (user == eater.Owner)
        {
            if (kind == VgEdibleKind.Food && TooFull(eater, 2000))
            {
                _popup.Self(user, Loc.GetString("vg-eating-cannot-self", ("food", food.Owner)), null);
                return;
            }

            Consume(user, eater, food, solution, kind);
            return;
        }

        switch (kind)
        {
            case VgEdibleKind.Food:
                // The mob is overfed and will refuse.
                if (TooFull(eater, 1000))
                {
                    _popup.Visible(eater,
                        Loc.GetString("vg-eating-feed-refuse", ("user", user), ("target", eater.Owner), ("food", food.Owner)),
                        Loc.GetString("vg-eating-feed-refuse-self", ("user", user), ("food", food.Owner)),
                        null,
                        PopupType.MediumCaution);
                    return;
                }

                _popup.Visible(eater,
                    Loc.GetString("vg-eating-feed-attempt", ("user", user), ("target", eater.Owner), ("food", food.Owner)),
                    Loc.GetString("vg-eating-feed-attempt-self", ("user", user), ("food", food.Owner)),
                    null,
                    PopupType.MediumCaution);
                break;
            case VgEdibleKind.Drink:
                _popup.Visible(user,
                    Loc.GetString("vg-eating-feed-attempt", ("user", user), ("target", eater.Owner), ("food", food.Owner)),
                    Loc.GetString("vg-drinking-feed-attempt-self", ("target", eater.Owner), ("food", food.Owner)),
                    null,
                    PopupType.MediumCaution);
                break;
            default:
                _popup.Visible(user,
                    Loc.GetString("vg-swallow-force-attempt", ("user", user), ("target", eater.Owner), ("food", food.Owner)),
                    Loc.GetString("vg-swallow-force-attempt-self", ("target", eater.Owner), ("food", food.Owner)),
                    null,
                    PopupType.MediumCaution);
                break;
        }

        _adminLog.Add(LogType.ForceFeed, LogImpact.Medium,
            $"{ToPrettyString(user):user} is forcing {ToPrettyString(eater.Owner):target} to eat {ToPrettyString(food.Owner):food} {SharedSolutionContainerSystem.ToPrettyString(solution.Comp.Solution)}");

        // vg13 do_mob(): neither of them moves, and the food stays in the feeder's hand.
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, FeedTime, new VgFeedDoAfterEvent(), eater, eater, food)
        {
            BreakOnMove = true,
            NeedHand = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
    }

    private void OnFeedDoAfter(Entity<VgNutritionComponent> ent, ref VgFeedDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used || !TryComp<EdibleComponent>(used, out var edible))
            return;

        args.Handled = true;
        var food = (used, edible);
        var user = args.User;
        if (!CanConsume(user, ent, food, out var solution))
            return;

        var kind = Kind(food);
        switch (kind)
        {
            case VgEdibleKind.Food:
                if (TooFull(ent, 2000))
                {
                    _popup.Self(user, Loc.GetString("vg-eating-cannot-other", ("food", used), ("target", ent.Owner)), null);
                    return;
                }

                _popup.Visible(ent,
                    Loc.GetString("vg-eating-feed", ("user", user), ("target", ent.Owner), ("food", used)),
                    Loc.GetString("vg-eating-feed-self", ("user", user), ("food", used)),
                    null,
                    PopupType.MediumCaution);
                break;
            case VgEdibleKind.Drink:
                _popup.Visible(user,
                    Loc.GetString("vg-eating-feed", ("user", user), ("target", ent.Owner), ("food", used)),
                    Loc.GetString("vg-drinking-feed-self", ("target", ent.Owner), ("food", used)),
                    null,
                    PopupType.MediumCaution);
                break;
            default:
                _popup.Visible(user,
                    Loc.GetString("vg-swallow-force", ("user", user), ("target", ent.Owner), ("food", used)),
                    Loc.GetString("vg-swallow-force-self", ("target", ent.Owner), ("food", used)),
                    null,
                    PopupType.MediumCaution);
                break;
        }

        _adminLog.Add(LogType.ForceFeed, LogImpact.Medium,
            $"{ToPrettyString(user):user} forced {ToPrettyString(ent.Owner):target} to eat {ToPrettyString(used):food}");
        Consume(user, ent, food, solution, kind);
    }

    /// <summary>
    ///     vg13 can_consume() up to the fullness check, and a drink's "closed" and "empty": a free mouth, something
    ///     left, and nothing in the way of it (a wrapper, a lid, things stored in it).
    /// </summary>
    private bool CanConsume(EntityUid user, EntityUid eater, Entity<EdibleComponent> food, out Entity<SolutionComponent> solution)
    {
        solution = default;

        // vg13 hasmouth(), and SS14's masks and helmets. SS14's own check also wants them within a metre of each
        // other, which a diagonal neighbour isn't; the click's reach already decided that.
        var attempt = new IngestionAttemptEvent(IngestionSystem.DefaultFlags);
        RaiseLocalEvent(eater, ref attempt);
        if (attempt.Cancelled)
        {
            if (attempt.Blocker is { } blocker)
                _popup.Self(user, Loc.GetString("ingestion-remove-mask", ("entity", blocker)), null);
            return false;
        }

        if (!_ingestion.CanAccessSolution(food, user, out var found, out _))
            return false;

        solution = found.Value;
        if (solution.Comp.Solution.Volume > FixedPoint2.Zero)
            return true;

        // This is mostly caused either by "persistent" food items or spamming.
        _popup.Self(user, Loc.GetString("vg-eating-nothing-left", ("food", food.Owner)), null);
        if (food.Comp.DestroyOnEmpty)
            QueueDel(food);
        return false;
    }

    /// <summary>
    ///     vg13 consume() and imbibe(): one bite, gulp or pill goes down.
    /// </summary>
    private void Consume(EntityUid user, Entity<VgNutritionComponent> eater, Entity<EdibleComponent> food, Entity<SolutionComponent> solution, VgEdibleKind kind)
    {
        var forceFed = user != eater.Owner;
        var available = _vgIngestion.AvailableVolume(eater);
        var before = new BeforeIngestedEvent(FixedPoint2.Zero, available, solution.Comp.Solution);
        if (available > FixedPoint2.Zero)
        {
            RaiseLocalEvent(food, ref before);
            RaiseLocalEvent(eater, ref before);
        }

        if (available <= FixedPoint2.Zero || before.Cancelled || before.Min > before.Max)
        {
            _popup.Self(user,
                forceFed
                    ? Loc.GetString("vg-eating-cannot-other", ("food", food.Owner), ("target", eater.Owner))
                    : Loc.GetString("vg-eating-cannot-self", ("food", food.Owner)),
                null);
            return;
        }

        var amount = before.Transfer;
        // vg13 drinks: your own gulp is amount_per_imbibe, one you're fed is gulp_size, a fifth of what's in there.
        if (kind == VgEdibleKind.Drink && forceFed)
            amount = FixedPoint2.Max(amount, FixedPoint2.New(MathF.Round(solution.Comp.Solution.Volume.Float() / 5)));
        amount = FixedPoint2.Clamp(amount, before.Min, before.Max);

        if (!forceFed)
        {
            switch (kind)
            {
                case VgEdibleKind.Food:
                    EatMessage(eater, food);
                    break;
                case VgEdibleKind.Drink:
                    _popup.Self(eater, Loc.GetString("vg-drinking-gulp", ("food", food.Owner)), null, PopupType.Small);
                    break;
                default:
                    _popup.Visible(eater,
                        Loc.GetString("vg-swallow-others", ("user", eater.Owner), ("food", food.Owner)),
                        Loc.GetString("vg-swallow", ("food", food.Owner)),
                        null,
                        PopupType.Small);
                    break;
            }

            _adminLog.Add(LogType.Ingestion, LogImpact.Low,
                $"{ToPrettyString(eater.Owner):target} ate {ToPrettyString(food.Owner):food} {SharedSolutionContainerSystem.ToPrettyString(solution.Comp.Solution)}");
        }

        // vg13 pills go down without a sound.
        if (kind != VgEdibleKind.Other)
        {
            // vg13's eatfood.ogg and drink.ogg, unless the thing has a sound of its own. SS14's are too soft to hear.
            var sound = food.Comp.UseSound ?? (kind == VgEdibleKind.Drink ? DrinkSound : EatSound);
            _audio.PlayPvs(sound, eater, AudioParams.Default.WithVolume(-3f).WithVariation(0.2f));
        }

        var split = _solutions.SplitSolution(solution, amount);
        if (before.Refresh)
            _solutions.TryAddSolution(solution, split);

        var ingesting = new IngestingEvent(food, split, forceFed);
        RaiseLocalEvent(eater, ref ingesting);

        _reaction.DoEntityReaction(eater, split, ReactionMethod.Ingestion);

        // Handled, so SS14's own sound and "Nom." are left out; the rest of what listens still hears it.
        var ingested = new IngestedEvent(user, eater, split, forceFed, false) { Handled = true };
        RaiseLocalEvent(food, ref ingested);

        var taste = _flavors.GetLocalizedFlavorsMessage(food.Owner, eater, split);
        if (!string.IsNullOrEmpty(taste))
            _popup.Self(eater, taste, null, PopupType.Small);

        _vgIngestion.TryIngest(eater, split);

        if (!_ingestion.IsEmpty(food))
        {
            _forensics.TransferDna(food, eater, false);
            return;
        }

        if (!food.Comp.DestroyOnEmpty)
            return;

        AfterConsume(user, eater, food, kind);
    }

    /// <summary>vg13 after_consume(): the last of it is gone, and what it leaves behind goes in the hand that held it.</summary>
    private void AfterConsume(EntityUid user, EntityUid eater, Entity<EdibleComponent> food, VgEdibleKind kind)
    {
        var attempt = new DestructionAttemptEvent();
        RaiseLocalEvent(food, attempt);
        if (attempt.Cancelled)
            return;

        if (kind == VgEdibleKind.Food)
        {
            _popup.Visible(eater,
                Loc.GetString("vg-eating-finish-others", ("user", eater), ("food", food.Owner)),
                Loc.GetString("vg-eating-finish", ("food", food.Owner)),
                null,
                PopupType.Small);
        }

        var finished = new FullyEatenEvent(user);
        RaiseLocalEvent(food, ref finished);

        var destruction = new DestructionEventArgs();
        RaiseLocalEvent(food, destruction);

        QueueDel(food);
    }

    /// <summary>vg13 attack()'s messages for eating something yourself, by how full you are.</summary>
    private void EatMessage(EntityUid eater, EntityUid food)
    {
        var fullness = Fullness(eater);
        var key = fullness switch
        {
            <= 50 => "vg-eating-starving",
            < 150 => "vg-eating-hungry",
            < 350 => "vg-eating-normal",
            < 550 => "vg-eating-full",
            _ => null,
        };

        if (key == null)
            return;

        // vg13 picks a snack's eatverb once, the first time it's bitten.
        var verb = EatVerbs[Math.Abs(food.Id) % EatVerbs.Length];
        _popup.Visible(eater,
            Loc.GetString(key + "-others", ("user", eater), ("food", food), ("verb", Loc.GetString($"vg-eating-verb-{verb}-s"))),
            Loc.GetString(key, ("food", food), ("verb", Loc.GetString($"vg-eating-verb-{verb}"))),
            null,
            PopupType.Small);
    }

    /// <summary>
    ///     vg13 <c>fullness = nutrition + nutriment in the body * 25</c>.
    /// </summary>
    public float Fullness(EntityUid eater)
    {
        return _nutrition.GetNutrition(eater) + _vgIngestion.ReagentAmount(eater, Nutriment) * 25;
    }

    /// <summary>
    ///     vg13 <c>fullness > 550 * (1 + overeatduration / divisor)</c>: the more you eat, the more you can eat.
    /// </summary>
    private bool TooFull(Entity<VgNutritionComponent> eater, float divisor)
    {
        return Fullness(eater) > 550 * (1 + eater.Comp.OverEatDuration / divisor);
    }

    private static VgEdibleKind Kind(Entity<EdibleComponent> food)
    {
        if (food.Comp.Edible == IngestionSystem.Food)
            return VgEdibleKind.Food;
        return food.Comp.Edible == IngestionSystem.Drink ? VgEdibleKind.Drink : VgEdibleKind.Other;
    }

    private enum VgEdibleKind : byte
    {
        Food,
        Drink,
        Other,
    }
}

/// <summary>vg13 do_mob() before feeding someone else a snack, a drink or a pill.</summary>
[Serializable, NetSerializable]
public sealed partial class VgFeedDoAfterEvent : SimpleDoAfterEvent;
