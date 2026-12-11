using System.Linq;
using Content.Server._VG.VGUI;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared._VG.VGUI;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Paper;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._VG.Disease.Virology;

/// <summary>
///     vg13 virology (code/modules/virus2): growth dishes, the incubator, the isolation centrifuge, the disease
///     analyser and the immunity scanner.
/// </summary>
public sealed partial class VgVirologySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Robust.Shared.Prototypes.IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private VgDiseaseSystem _disease = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgSterility _sterility = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    public const string Water = "Water";
    public const string DishPrototype = "VgVirusDish";
    public const string BrokenDishPrototype = "VgBrokenDish";

    private static readonly ProtoId<TagPrototype> VialTag = "CentrifugeCompatible";

    private static readonly SoundSpecifier Click = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");
    private static readonly SoundSpecifier Ping = new SoundPathSpecifier("/Audio/_VG/Machines/notify.ogg");
    private static readonly SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
    private static readonly SoundSpecifier Buzz = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");
    private static readonly SoundSpecifier Heps = new SoundPathSpecifier("/Audio/_VG/Machines/heps.ogg");
    private static readonly SoundSpecifier Fax = new SoundPathSpecifier("/Audio/_VG/Effects/fax.ogg");
    private static readonly SoundSpecifier Scan = new SoundPathSpecifier("/Audio/_VG/Items/detscan.ogg");
    private static readonly SoundSpecifier ShatterSound = new SoundCollectionSpecifier("GlassBreak");

    /// <summary>
    ///     vg13 machinery process(): every 2 seconds.
    /// </summary>
    private static readonly TimeSpan ProcessDelay = TimeSpan.FromSeconds(2);

    private static readonly Dictionary<VgAntigenFamily, float> DishAntigens = new()
    {
        [VgAntigenFamily.Blood] = 1,
        [VgAntigenFamily.Common] = 1,
    };

    private static readonly Dictionary<VgEffectDanger, float> DishBadness = new()
    {
        [VgEffectDanger.Helpful] = 1,
        [VgEffectDanger.Flavor] = 2,
        [VgEffectDanger.Annoying] = 2,
        [VgEffectDanger.Hindrance] = 2,
        [VgEffectDanger.Harmful] = 2,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgVirusDishComponent, MapInitEvent>(OnDishMapInit);
        SubscribeLocalEvent<VgVirusDishComponent, OpenableOpenedEvent>(OnDishOpened);
        SubscribeLocalEvent<VgVirusDishComponent, OpenableClosedEvent>(OnDishClosed);
        SubscribeLocalEvent<VgVirusDishComponent, GotEquippedHandEvent>(OnDishPickedUp);
        SubscribeLocalEvent<VgVirusDishComponent, AttackedEvent>(OnDishAttacked);
        SubscribeLocalEvent<VgVirusDishComponent, LandEvent>(OnDishLanded);
        SubscribeLocalEvent<VgVirusDishComponent, ExaminedEvent>(OnDishExamined);
        SubscribeLocalEvent<VgVirusDishComponent, GetVerbsEvent<ExamineVerb>>(OnDishVerbs);
        SubscribeLocalEvent<VgVirusDishComponent, SolutionChangedEvent>(OnDishSolutionChanged);

        InitializeMachines();
        InitializeAnalyser();
        InitializeSplicer();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var dishes = EntityQueryEnumerator<VgVirusDishComponent>();
        while (dishes.MoveNext(out var uid, out var dish))
        {
            if (dish.Disease is not { } d || (d.Spread & VgSpread.Airborne) == 0 || now < dish.NextCloud || !IsOpen(uid))
                continue;
            if (_container.IsEntityInContainer(uid) && !_hands.IsHolding(Transform(uid).ParentUid, uid))
                continue;

            dish.NextCloud = now + dish.CloudDelay;
            _disease.SpawnCloud(Transform(uid).Coordinates, dish.LastOpener, new[] { d }, false);
        }

        UpdateMachines(now);
        UpdateSplicers(now);
    }

    #region Dish

    private void OnDishMapInit(Entity<VgVirusDishComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.RandomDisease && ent.Comp.Disease == null)
        {
            var d = _disease.RandomWeightedDisease(VgDiseaseSource.Dish);
            _disease.MakeRandom(d, (50, 90), (10, 100), DishAntigens, DishBadness);
            d.Origin = "Growth dish";
            ent.Comp.Disease = d;
            ent.Comp.Growth = _random.Next(5, 51);
        }

        RenameDish(ent);
        UpdateDish(ent);
    }

    public bool IsOpen(EntityUid dish)
    {
        return TryComp<OpenableComponent>(dish, out var openable) && openable.Opened;
    }

    /// <summary>
    ///     Puts a strain in a dish, as the centrifuge prints one.
    /// </summary>
    public void SetDisease(Entity<VgVirusDishComponent> ent, VgDisease? disease, float growth = 0)
    {
        ent.Comp.Disease = disease;
        ent.Comp.Growth = growth;
        ent.Comp.Info = string.Empty;
        ent.Comp.Analysed = false;
        RenameDish(ent);
        UpdateDish(ent);
    }

    public VgDisease? DishDisease(EntityUid dish)
    {
        return TryComp<VgVirusDishComponent>(dish, out var comp) ? comp.Disease : null;
    }

    /// <summary>
    ///     "growth dish (Unknown Virus)", or its database name once analysed.
    /// </summary>
    private void RenameDish(Entity<VgVirusDishComponent> ent)
    {
        var name = ent.Comp.Disease is { } d
            ? Loc.GetString("vg-virology-dish-named", ("name", _disease.DbName(d)))
            : Loc.GetString("vg-virology-dish");
        _meta.SetEntityName(ent, name);
    }

    /// <summary>
    ///     vg13 virusdish update_icon().
    /// </summary>
    private void UpdateDish(Entity<VgVirusDishComponent> ent)
    {
        var d = ent.Comp.Disease;
        var outdated = ent.Comp.Info.StartsWith("OUTDATED", StringComparison.Ordinal);
        _appearance.SetData(ent, VgVirologyVisuals.Dish, new VgDishVisual(d != null, d?.Color ?? Color.White, d?.Pattern ?? 1,
            d?.PatternColor ?? Color.White, ent.Comp.Growth, IsOpen(ent), ent.Comp.Analysed, outdated));
    }

    private void OnDishOpened(Entity<VgVirusDishComponent> ent, ref OpenableOpenedEvent args)
    {
        if (args.User is { } user)
        {
            ent.Comp.LastOpener = user;
            ent.Comp.Disease?.Log.Add($"Containment dish opened by {ToPrettyString(user)}.");
            InfectionAttempt(ent, user);
        }

        UpdateDish(ent);
    }

    private void OnDishClosed(Entity<VgVirusDishComponent> ent, ref OpenableClosedEvent args)
    {
        if (args.User is { } user)
            ent.Comp.Disease?.Log.Add($"Containment dish closed by {ToPrettyString(user)}.");
        UpdateDish(ent);
    }

    private void OnDishPickedUp(Entity<VgVirusDishComponent> ent, ref GotEquippedHandEvent args)
    {
        InfectionAttempt(ent, args.User);
    }

    /// <summary>
    ///     vg13 virusdish infection_attempt(): an open dish held in a bare (or bleeding) hand passes its pathogen on.
    /// </summary>
    private void InfectionAttempt(Entity<VgVirusDishComponent> ent, EntityUid mob)
    {
        if (!IsOpen(ent) || ent.Comp.Disease is not { } d || !_hands.IsHolding(mob, ent))
            return;

        var block = _disease.ContactSterile(mob, Content.Shared._VG.Body.VgBodyParts.Hands);
        var bleeding = _disease.Bleeding(mob, Content.Shared._VG.Body.VgBodyParts.Hands);
        _disease.AssumeContactDiseases(mob, new[] { d }, ent, block, bleeding);
    }

    /// <summary>
    ///     vg13 virusdish attackby(): hit with a weapon on harm intent, it's smashed to bits.
    /// </summary>
    private void OnDishAttacked(Entity<VgVirusDishComponent> ent, ref AttackedEvent args)
    {
        if (args.Used == args.User)
            return;

        _vgPopup.Visible(ent, Loc.GetString("vg-virology-dish-smashed"), null, null);
        Shatter(ent, args.User);
    }

    private void OnDishLanded(Entity<VgVirusDishComponent> ent, ref LandEvent args)
    {
        if (_container.IsEntityInContainer(ent))
            return;

        _vgPopup.Visible(ent, Loc.GetString("vg-virology-dish-shatters"), null, null);
        Shatter(ent, args.User);
    }

    /// <summary>
    ///     vg13 virusdish shatter(): broken glass carrying the pathogen, and (airborne) a cloud per 40% infection chance.
    /// </summary>
    public void Shatter(Entity<VgVirusDishComponent> ent, EntityUid? user)
    {
        var coords = Transform(ent).Coordinates;
        var broken = Spawn(BrokenDishPrototype, coords);
        _audio.PlayPvs(ShatterSound, coords);

        if (ent.Comp.Disease is { } d)
        {
            _appearance.SetData(broken, VgVirologyVisuals.Dish, new VgDishVisual(true, d.Color, d.Pattern, d.PatternColor,
                ent.Comp.Growth, true, false, false));
            _disease.Contaminate(broken, d, forced: true, decay: false);
            d.Log.Add($"Containment dish shattered by {(user == null ? "nobody" : ToPrettyString(user.Value))}.");
            if ((d.Spread & VgSpread.Airborne) != 0)
            {
                for (var strength = d.InfectionChance; strength > 0; strength -= 40)
                {
                    _disease.SpawnCloud(coords, user, new[] { d }, false);
                }
            }
        }
        else
        {
            _appearance.SetData(broken, VgVirologyVisuals.Dish, new VgDishVisual(false, Color.White, 1, Color.White, 0, true,
                false, false));
        }

        QueueDel(ent);
    }

    private void OnDishExamined(Entity<VgVirusDishComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Disease == null)
            args.PushMarkup(Loc.GetString("vg-virology-dish-disinfected"));
        args.PushMarkup(Loc.GetString(IsOpen(ent) ? "vg-virology-dish-lid-open" : "vg-virology-dish-lid-closed"));
        if (ent.Comp.Info != string.Empty)
            args.PushMarkup(Loc.GetString("vg-virology-dish-sticker"));
    }

    /// <summary>
    ///     vg13 virusdish examine(), as the incubator's examine button prints it.
    /// </summary>
    private void ExamineDish(EntityUid uid, EntityUid user)
    {
        if (!TryComp<VgVirusDishComponent>(uid, out var dish))
            return;
        _vgPopup.Self(user, Name(uid), null);
        if (dish.Disease == null)
            _vgPopup.Self(user, Loc.GetString("vg-virology-dish-disinfected"), null);
        _vgPopup.Self(user, Loc.GetString(IsOpen(uid) ? "vg-virology-dish-lid-open" : "vg-virology-dish-lid-closed"), null);
        if (dish.Info != string.Empty)
            _vgPopup.Self(user, Loc.GetString("vg-virology-dish-sticker"), null);
    }

    private void OnDishVerbs(Entity<VgVirusDishComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (ent.Comp.Info == string.Empty || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var session = actor.PlayerSession;
        args.Verbs.Add(new ExamineVerb
        {
            Text = Loc.GetString("vg-virology-dish-read"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/examine.svg.192dpi.png")),
            Act = () => ShowPage(session, Name(ent), ent.Comp.Info, 600, 300),
        });
    }

    /// <summary>
    ///     vg13 virusdish on_reagent_change(): blood in the dish takes up its pathogen, if it spreads by blood.
    /// </summary>
    private void OnDishSolutionChanged(Entity<VgVirusDishComponent> ent, ref SolutionChangedEvent args)
    {
        if (ent.Comp.Disease is not { } d || (d.Spread & VgSpread.Blood) == 0 ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var dishSoln) || dishSoln.Value.Owner != args.Solution.Owner)
            return;

        var solution = args.Solution.Comp.Solution;
        if (!solution.Contents.Any(r => IsBlood(r.Reagent)) ||
            solution.Contents.All(r => !IsBlood(r.Reagent) || VgDiseaseSystem.PathogenData(r.Reagent)?.Strains.Contains(d.Key) == true))
            return;

        _disease.TagBlood(solution, IsBlood, new[] { d });
        _solutions.UpdateChemicals(args.Solution);
    }

    private static bool IsBlood(ReagentId reagent)
    {
        return reagent.Data?.Any(d => d is DnaData) == true || reagent.Prototype.Id.Contains("Blood");
    }

    /// <summary>
    ///     A dish's growth medium as an incubator.
    /// </summary>
    private sealed class DishIncubator(VgVirologySystem system, Entity<SolutionComponent> soln, int focus) : IVgIncubator
    {
        public int FocusStage => focus;

        public bool Has(string reagent, float amount)
        {
            return soln.Comp.Solution.GetTotalPrototypeQuantity(reagent) >= amount;
        }

        public bool Remove(string reagent, float amount)
        {
            if (soln.Comp.Solution.GetTotalPrototypeQuantity(reagent) <= FixedPoint2.Zero)
                return false;
            system._solutions.RemoveReagent(soln, reagent, amount);
            return true;
        }
    }

    /// <summary>
    ///     vg13 virusdish incubate(): virus food grows it, water shrinks it, and the rest may mutate it.
    /// </summary>
    public VgIncubationResult? Incubate(Entity<VgVirusDishComponent> ent, float mutateChance, float growthRate, int focus = 0)
    {
        if (ent.Comp.Disease is not { } d || !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln))
            return null;

        var medium = new DishIncubator(this, soln.Value, focus);
        if (medium.Remove(VgDiseaseSystem.VirusFood, 0.2f))
            ent.Comp.Growth = Math.Min(ent.Comp.Growth + growthRate, 100);
        if (medium.Remove(Water, 0.2f))
            ent.Comp.Growth = Math.Max(ent.Comp.Growth - growthRate, 0);

        var result = _disease.Incubate(d, medium, mutateChance);
        if (result.Major && ent.Comp.Info != string.Empty && !ent.Comp.Info.StartsWith("OUTDATED", StringComparison.Ordinal))
        {
            // vg13: a mutated strain's sticker no longer matches it.
            ent.Comp.Info = "OUTDATED : " + ent.Comp.Info;
            ent.Comp.Analysed = false;
        }

        UpdateDish(ent);
        return result;
    }

    #endregion

    /// <summary>
    ///     Opens a vg13 /datum/browser popup for one player.
    /// </summary>
    public void ShowPage(ICommonSession session, string title, string html, int width, int height)
    {
        RaiseNetworkEvent(new VgBrowserPageEvent(title, html, width, height), session);
    }

    /// <summary>
    ///     vg13 alert_noise(): "pings", "beeps" or "buzzes", with its sound.
    /// </summary>
    private void AlertNoise(EntityUid machine, string kind = "ping")
    {
        var sound = kind switch
        {
            "beep" => Beep,
            "buzz" => Buzz,
            _ => Ping,
        };
        _vgPopup.Visible(machine, Loc.GetString($"vg-virology-{kind}", ("machine", machine)), null, null);
        _audio.PlayPvs(sound, machine, AudioParams.Default.WithVolume(-3));
    }
}
