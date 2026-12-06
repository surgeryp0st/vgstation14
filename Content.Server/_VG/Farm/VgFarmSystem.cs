using System.Linq;
using System.Numerics;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Farm;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Farm;

/// <summary>
///     vg13 farm_animals.dm (chickens and chicks), egg.dm and eggincubator.dm. Everything here ticks at vg13's 2 s
///     (mob Life() and the object and machine processing loops).
/// </summary>
public sealed class VgFarmSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly TimeSpan TickTime = TimeSpan.FromSeconds(2);
    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgChickenComponent, MapInitEvent>(OnChickenMapInit);
        SubscribeLocalEvent<VgChickenComponent, InteractUsingEvent>(OnChickenInteractUsing);
        SubscribeLocalEvent<VgChickenComponent, VgGrabIntentHandEvent>(OnChickenPluck);

        SubscribeLocalEvent<VgEggComponent, AfterInteractEvent>(OnEggAfterInteract);
        SubscribeLocalEvent<VgEggComponent, InteractUsingEvent>(OnEggInteractUsing);
        SubscribeLocalEvent<VgEggComponent, LandEvent>(OnEggLand);
        SubscribeLocalEvent<VgEggComponent, ThrowDoHitEvent>(OnEggHit);

        SubscribeLocalEvent<VgEggIncubatorComponent, InteractUsingEvent>(OnIncubatorInteractUsing);

        SubscribeLocalEvent<VgEggIncubatorComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnIncubatorConveyorAct);
        SubscribeLocalEvent<VgBoxComponent, MapInitEvent>((uid, comp, _) => SetBoxSize((uid, comp), comp.Size));
        SubscribeLocalEvent<VgBoxComponent, Content.Shared.Mobs.MobStateChangedEvent>((uid, _, args) =>
            _appearance.SetData(uid, VgBoxVisuals.Dead, args.NewMobState == Content.Shared.Mobs.MobState.Dead));
        SubscribeLocalEvent<VgBoxComponent, ExaminedEvent>(OnBoxExamined);
        SubscribeLocalEvent<VgBoxComponent, Content.Shared.Tools.Systems.BeforeToolRefinedEvent>(OnBoxRefined);
        SubscribeLocalEvent<VgEggIncubatorComponent, ExaminedEvent>(OnIncubatorExamined);
        SubscribeLocalEvent<VgEggIncubatorComponent, GetVerbsEvent<AlternativeVerb>>(OnIncubatorVerbs);
    }

    private void Visible(EntityUid uid, string key, params (string, object)[] args)
    {
        _vgPopup.Visible(uid, Loc.GetString(key, args), null, null);
    }

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, Loc.GetString(key, args), null);
    }

    /// <summary>vg13 animal_count[/mob/living/simple_animal/chicken].</summary>
    public int ChickenCount()
    {
        var count = 0;
        var query = EntityQueryEnumerator<VgChickenComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_mobState.IsDead(uid))
                count++;
        }

        return count;
    }

    private bool Is(EntityUid uid, EntProtoId proto)
    {
        if (Prototype(uid) is not { } p)
            return false;
        return p.ID == proto || _proto.EnumerateParents<EntityPrototype>(p.ID).Any(parent => parent.ID == proto);
    }

    #region Chickens

    /// <summary>vg13 chicken New(): a random body colour, 5% a white Pomf chicken.</summary>
    private void OnChickenMapInit(Entity<VgChickenComponent> ent, ref MapInitEvent args)
    {
        var comp = ent.Comp;
        if (comp.Color == null)
        {
            if (_random.Prob(comp.PomfChance))
            {
                comp.Color = "white";
                _meta.SetEntityName(ent, Loc.GetString("vg-chicken-pomf"));
            }
            else
                comp.Color = _random.Pick(comp.Colors);
            Dirty(ent);
        }

        _appearance.SetData(ent, VgChickenVisuals.Color, comp.Color);
    }

    /// <summary>vg13 chicken attackby(): feeding it wheat.</summary>
    private void OnChickenInteractUsing(Entity<VgChickenComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Is(args.Used, ent.Comp.Feed))
            return;
        args.Handled = true;

        if (_mobState.IsDead(ent) || ent.Comp.EggsLeft >= ent.Comp.MaxEggs)
        {
            Self(args.User, "vg-chicken-not-hungry", ("chicken", ent.Owner));
            return;
        }

        _vgPopup.Visible(args.User,
            Loc.GetString("vg-chicken-feed-others", ("user", args.User), ("food", args.Used), ("chicken", ent.Owner)),
            Loc.GetString("vg-chicken-feed-self", ("food", args.Used), ("chicken", ent.Owner)), null);
        QueueDel(args.Used);
        ent.Comp.EggsLeft += _random.Next(1, 5);
    }

    /// <summary>vg13 chicken attack_hand() on grab intent: a feather, while it has any and is alive.</summary>
    private void OnChickenPluck(Entity<VgChickenComponent> ent, ref VgGrabIntentHandEvent args)
    {
        if (args.Handled || _mobState.IsDead(ent))
            return;
        args.Handled = true;
        Pluck(ent, args.User);
    }

    public bool Pluck(Entity<VgChickenComponent> ent, EntityUid user)
    {
        var comp = ent.Comp;
        if (comp.Feathers <= 0)
        {
            Self(user, "vg-chicken-no-feathers", ("chicken", ent.Owner));
            return false;
        }

        _vgPopup.Visible(user, Loc.GetString("vg-chicken-pluck-others", ("user", user), ("chicken", ent.Owner)),
            Loc.GetString("vg-chicken-pluck-self", ("chicken", ent.Owner)), null);
        comp.Feathers--;
        // vg13: only brown, black or white feathers; anything else is brown.
        var feather = comp.FeatherProtos.GetValueOrDefault(comp.Color ?? "brown", comp.FeatherProtos["brown"]);
        Spawn(feather, Transform(ent).Coordinates);
        if (comp.Feathers == 0)
            _appearance.SetData(ent, VgChickenVisuals.Plucked, true);
        return true;
    }

    /// <summary>vg13 chicken Life(): feathers grow back 5 minutes after it's down to 2.</summary>
    private void RegrowFeathers(Entity<VgChickenComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.Feathers > 2)
            return;

        comp.FeatherRegen += TickTime;
        if (comp.FeatherRegen == TickTime)
            Visible(ent, "vg-chicken-regrowing", ("chicken", ent.Owner));
        if (comp.FeatherRegen < comp.RegrowTime)
            return;

        comp.Feathers = comp.MaxFeathers;
        comp.FeatherRegen = TimeSpan.Zero;
        Visible(ent, "vg-chicken-regrown", ("chicken", ent.Owner));
        _appearance.SetData(ent, VgChickenVisuals.Plucked, false);
    }

    /// <summary>vg13 chicken Life(): laying.</summary>
    private void ChickenLife(Entity<VgChickenComponent> ent, ref int chickens)
    {
        var comp = ent.Comp;
        if (!_mobState.IsDead(ent))
            RegrowFeathers(ent);
        if (comp.EggsLeft <= 0 || _mobState.IsDead(ent) || !_random.Prob(comp.LayChance))
            return;

        Visible(ent, "vg-chicken-lays", ("chicken", ent.Owner), ("variant", _random.Next(4)));
        comp.EggsLeft--;
        var coords = Transform(ent).Coordinates;
        var egg = Spawn(comp.Egg, coords.Offset(new Vector2(_random.Next(-6, 7), _random.Next(-6, 7)) / 32f));
        if (chickens < VgFarm.AnimalChildCap && _random.Prob(comp.FertileChance) && TryComp<VgEggComponent>(egg, out var eggComp))
            eggComp.Fertile = true;
    }

    /// <summary>vg13 chick Life(): growing up while nobody plays it.</summary>
    private void ChickLife(Entity<VgChickComponent> ent)
    {
        if (_mobState.IsDead(ent) || TryComp<MindContainerComponent>(ent, out var mind) && mind.HasMind)
            return;

        ent.Comp.AmountGrown += _random.Next(1, 3);
        if (ent.Comp.AmountGrown < 100 || _container.IsEntityInContainer(ent))
            return;

        Spawn(ent.Comp.GrowsInto, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    #endregion

    #region Eggs

    /// <summary>vg13 egg afterattack(): cracking it into an open container on any intent but help.</summary>
    private void OnEggAfterInteract(Entity<VgEggComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;
        if (HasComp<VgFoodComponent>(target) || _openable.IsClosed(target) ||
            !_solution.TryGetRefillableSolution(target, out var targetSoln, out var targetSolution))
            return;
        if (_combat.GetIntent(args.User) == VgIntent.Help)
            return;
        args.Handled = true;

        if (targetSolution.AvailableVolume <= 0)
        {
            Self(args.User, "vg-egg-target-full", ("target", target));
            return;
        }

        Spawn(ent.Comp.Shell, Transform(target).Coordinates);
        _audio.PlayPvs(ent.Comp.CrackSound, ent);
        if (_solution.TryGetSolution(ent.Owner, "food", out var soln, out var solution))
        {
            var split = _solution.SplitSolution(soln.Value, solution.Volume);
            _solution.TryAddSolution(targetSoln.Value, split);
        }

        var full = targetSolution.AvailableVolume <= 0 ? Loc.GetString("vg-egg-crack-full") : string.Empty;
        _vgPopup.Visible(args.User,
            Loc.GetString("vg-egg-crack-others", ("user", args.User), ("target", target)),
            Loc.GetString("vg-egg-crack-self", ("egg", ent.Owner), ("target", target), ("full", full)), null);
        QueueDel(ent);
    }

    /// <summary>vg13 egg attackby() with a crayon: these colours take, the rest don't.</summary>
    private static readonly Dictionary<string, string> EggColors = new()
    {
        { "CrayonBlue", "blue" }, { "CrayonGreen", "green" }, { "CrayonMime", "mime" }, { "CrayonOrange", "orange" },
        { "CrayonPurple", "purple" }, { "CrayonRainbow", "rainbow" }, { "CrayonRed", "red" }, { "CrayonYellow", "yellow" },
    };

    /// <summary>vg13 egg attackby(): a crayon colours it; a container of nothing but 5+ units of flour makes dough.</summary>
    private void OnEggInteractUsing(Entity<VgEggComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<Content.Shared.Crayon.CrayonComponent>(args.Used))
        {
            args.Handled = true;
            if (Prototype(args.Used) is not { } crayon || !EggColors.TryGetValue(crayon.ID, out var color))
            {
                Self(args.User, "vg-egg-refuses-colour", ("egg", ent.Owner));
                return;
            }

            Self(args.User, "vg-egg-colour", ("egg", ent.Owner), ("colour", color));
            EnsureComp<AppearanceComponent>(ent);
            _appearance.SetData(ent, VgEggVisuals.Color, color);
            return;
        }
        if (!_solution.TryGetDrainableSolution(args.Used, out var soln, out var solution) &&
            !_solution.TryGetRefillableSolution(args.Used, out soln, out solution))
            return;
        if (solution.Contents.Count != 1 || solution.GetTotalPrototypeQuantity("Flour") < 5)
            return;
        args.Handled = true;

        _solution.RemoveReagent(soln.Value, "Flour", 5);
        var coords = Transform(ent).Coordinates;
        Spawn(ent.Comp.Shell, coords);
        Spawn(ent.Comp.Dough, coords);
        Self(args.User, "vg-egg-dough");
        QueueDel(ent);
    }

    /// <summary>vg13 egg throw_impact(): squashed where it lands.</summary>
    private void OnEggLand(Entity<VgEggComponent> ent, ref LandEvent args)
    {
        Squash(ent);
    }

    /// <summary>vg13 egg throw_impact(): a turf it hits squashes it, and walls are turfs there.</summary>
    private void OnEggHit(Entity<VgEggComponent> ent, ref ThrowDoHitEvent args)
    {
        if (Transform(args.Target).Anchored && TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(args.Target, out var wall) &&
            (wall.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.WallLayer) != 0)
        {
            Squash(ent);
        }
    }

    private void Squash(Entity<VgEggComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || _container.IsEntityInContainer(ent))
            return;

        var coords = Transform(ent).Coordinates;
        Spawn(ent.Comp.Smudge, coords);
        Spawn(ent.Comp.Shell, coords);
        if (_solution.TryGetSolution(ent.Owner, "food", out var soln, out var solution) && solution.Volume > 0)
            _puddle.TrySpillAt(coords, _solution.SplitSolution(soln.Value, solution.Volume), out _);
        Visible(ent, "vg-egg-squashed", ("egg", ent.Owner));
        _audio.PlayPvs(ent.Comp.SquashSound, coords);
        QueueDel(ent);
    }

    /// <summary>vg13 egg process(): a fertile egg grows while it lies on a turf, and stops for good otherwise.</summary>
    private void EggLife(Entity<VgEggComponent> ent)
    {
        if (!ent.Comp.Fertile)
            return;
        if (_container.IsEntityInContainer(ent))
        {
            ent.Comp.Fertile = false;
            return;
        }

        ent.Comp.AmountGrown += _random.Next(1, 3);
        if (ent.Comp.AmountGrown >= 100)
            Hatch(ent);
    }

    /// <summary>vg13 egg hatch().</summary>
    public void Hatch(Entity<VgEggComponent> ent)
    {
        Visible(ent, "vg-egg-hatches", ("egg", ent.Owner));
        var coords = Transform(ent).Coordinates;
        Spawn(ent.Comp.Shell, coords);
        Spawn(ent.Comp.HatchType, coords);
        QueueDel(ent);
    }

    #endregion

    #region Incubator

    private BaseContainer Slots(Entity<VgEggIncubatorComponent> ent) => _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    private void OnIncubatorInteractUsing(Entity<VgEggIncubatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !Accepts(ent, args.Used))
            return;
        args.Handled = true;

        var slots = Slots(ent);
        if (slots.ContainedEntities.Count >= ent.Comp.Limit)
        {
            Self(args.User, "vg-incubator-full", ("incubator", ent.Owner));
            return;
        }

        if (ChickenCount() >= VgFarm.AnimalChildCap)
        {
            Self(args.User, "vg-incubator-enough");
            return;
        }

        if (!_container.Insert(args.Used, slots))
            return;
        if (ent.Comp.Spawn != null)
            EnsureComp<VgCloningProgressComponent>(args.Used);
        _vgPopup.Visible(args.User,
            Loc.GetString("vg-incubator-add-others", ("user", args.User), ("egg", args.Used), ("incubator", ent.Owner)),
            Loc.GetString("vg-incubator-add-self", ("egg", args.Used), ("incubator", ent.Owner)), null);
    }

    /// <summary>vg13 conveyor_act(): an egg (box meat) on the belt goes in if there's room.</summary>
    private void OnIncubatorConveyorAct(Entity<VgEggIncubatorComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (!Accepts(ent, args.Item))
            return;
        var slots = Slots(ent);
        if (slots.ContainedEntities.Count >= ent.Comp.Limit || ChickenCount() >= VgFarm.AnimalChildCap)
            return;
        if (!_container.Insert(args.Item, slots))
            return;
        if (ent.Comp.Spawn != null)
            EnsureComp<VgCloningProgressComponent>(args.Item);
        args.Handled = true;
    }

    /// <summary>vg13 input_path: eggs, or the box cloner's box meat.</summary>
    private bool Accepts(Entity<VgEggIncubatorComponent> ent, EntityUid used)
    {
        if (ent.Comp.Input is not { } input)
            return HasComp<VgEggComponent>(used);
        // istype(): the prototype or anything inheriting it (pork is box meat too).
        if (MetaData(used).EntityPrototype is not { } proto)
            return false;
        foreach (var parent in _proto.EnumerateParents(proto, includeSelf: true))
        {
            if (parent.ID == input)
                return true;
        }
        return false;
    }

    /// <summary>vg13 interact(): each slot's progress (the window's lines).</summary>
    private void OnIncubatorExamined(Entity<VgEggIncubatorComponent> ent, ref ExaminedEvent args)
    {
        var eggs = Slots(ent).ContainedEntities;
        if (eggs.Count == 0)
        {
            args.PushMarkup(Loc.GetString("vg-incubator-empty", ("incubator", ent.Owner)));
            return;
        }

        for (var i = 0; i < eggs.Count; i++)
        {
            var grown = TryComp<VgEggComponent>(eggs[i], out var egg) ? egg.AmountGrown
                : CompOrNull<VgCloningProgressComponent>(eggs[i])?.Amount ?? 0;
            args.PushMarkup(Loc.GetString("vg-incubator-slot", ("slot", i + 1), ("grown", grown)));
        }
    }

    /// <summary>vg13 Topic(): ejecting a slot.</summary>
    private void OnIncubatorVerbs(Entity<VgEggIncubatorComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var eggs = Slots(ent).ContainedEntities;
        for (var i = 0; i < eggs.Count; i++)
        {
            var egg = eggs[i];
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("vg-incubator-eject-verb", ("slot", i + 1)),
                Act = () => Eject(ent, egg),
            });
        }
    }

    private void Eject(Entity<VgEggIncubatorComponent> ent, EntityUid egg)
    {
        if (!_container.TryGetContainingContainer(egg, out var container) || container.Owner != ent.Owner)
            return;
        _container.Remove(egg, container, destination: Transform(ent).Coordinates);
        Visible(ent, "vg-incubator-release", ("egg", egg), ("incubator", ent.Owner));
    }

    /// <summary>vg13 process() and handle_growth().</summary>
    private void IncubatorProcess(Entity<VgEggIncubatorComponent> ent)
    {
        var eggs = Slots(ent).ContainedEntities;
        var active = eggs.Count > 0 && _power.IsPowered(ent);
        _appearance.SetData(ent, VgEggIncubatorVisuals.Active, active);
        if (!active)
            return;

        var hatched = false;
        foreach (var uid in eggs.ToArray())
        {
            // vg13 box_cloner handle_growth(): the meat grows into a box, and is gone.
            if (ent.Comp.Spawn is { } spawn)
            {
                var progress = EnsureComp<VgCloningProgressComponent>(uid);
                progress.Amount += _random.Next(2, 4) + ent.Comp.SpeedBonus;
                if (progress.Amount < 100)
                    continue;
                Eject(ent, uid);
                Spawn(spawn, Transform(ent).Coordinates);
                QueueDel(uid);
                hatched = true;
                continue;
            }

            if (!TryComp<VgEggComponent>(uid, out var egg))
                continue;
            egg.AmountGrown += _random.Next(2, 4) + ent.Comp.SpeedBonus;
            if (egg.AmountGrown < 100)
                continue;

            Eject(ent, uid);
            Hatch((uid, egg));
            hatched = true;
        }

        if (hatched)
            _audio.PlayPvs(ent.Comp.DingSound, ent);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;
        _nextTick = _timing.CurTime + TickTime;

        var chickens = ChickenCount();
        var chickenQuery = EntityQueryEnumerator<VgChickenComponent>();
        while (chickenQuery.MoveNext(out var uid, out var comp))
            ChickenLife((uid, comp), ref chickens);

        var chickQuery = EntityQueryEnumerator<VgChickComponent>();
        while (chickQuery.MoveNext(out var uid, out var comp))
            ChickLife((uid, comp));

        var eggQuery = EntityQueryEnumerator<VgEggComponent>();
        while (eggQuery.MoveNext(out var uid, out var comp))
            EggLife((uid, comp));

        var incubatorQuery = EntityQueryEnumerator<VgEggIncubatorComponent>();
        while (incubatorQuery.MoveNext(out var uid, out var comp))
            IncubatorProcess((uid, comp));

        var boxQuery = EntityQueryEnumerator<VgBoxComponent>();
        while (boxQuery.MoveNext(out var uid, out var comp))
            BoxLife((uid, comp));
    }

    #region Boxen

    /// <summary>vg13 box Life(): fattening, and growing a size.</summary>
    private void BoxLife(Entity<VgBoxComponent> ent)
    {
        if (_mobState.IsDead(ent) || ent.Comp.Size >= ent.Comp.MaxSize)
            return;
        ent.Comp.Fat += _random.Next(0, 3);
        if (ent.Comp.Fat <= ent.Comp.GrowthBar)
            return;
        SetBoxSize(ent, ent.Comp.Size + 1);
    }

    /// <summary>vg13 updatefat().</summary>
    public void SetBoxSize(Entity<VgBoxComponent> ent, int size)
    {
        ent.Comp.Size = Math.Min(size, ent.Comp.MaxSize);
        ent.Comp.Fat = 0;
        _appearance.SetData(ent, VgBoxVisuals.Size, ent.Comp.Size);
    }

    private void OnBoxExamined(Entity<VgBoxComponent> ent, ref ExaminedEvent args)
    {
        var key = ent.Comp.Size switch
        {
            <= 2 => "vg-box-size-small",
            3 => "vg-box-size-normal",
            _ => "vg-box-size-big",
        };
        args.PushMarkup(Loc.GetString(key, ("box", ent.Owner)));
    }

    /// <summary>vg13 meat_amount = size: butchering gives one box meat a size (SS14's refining spawns the first).</summary>
    private void OnBoxRefined(Entity<VgBoxComponent> ent, ref Content.Shared.Tools.Systems.BeforeToolRefinedEvent args)
    {
        if (args.Cancelled)
            return;
        var coords = Transform(ent).Coordinates;
        for (var i = 1; i < ent.Comp.Size; i++)
            Spawn(ent.Comp.Meat, coords);
    }

    #endregion
}
