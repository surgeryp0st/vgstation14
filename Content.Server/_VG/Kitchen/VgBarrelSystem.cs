using Content.Server.Atmos.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Temperature;
using Content.Shared.Throwing;
using System.Numerics;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 reagent_dispenser.dm cauldrons and barrels, server side. Cauldrons: taken apart with their tool, dumping what's
///     inside. Barrels: a hot item lights a metal one with a fuel in it and oxygen around (vg13 start_fire()); lit, every
///     2 s it burns its first fuel of plasma, glycerol, welding fuel, ethanol (vg13 possible_fuels), using up oxygen and
///     giving off CO2, sometimes setting its tile alight, and goes out without fuel or oxygen; it's a cooktop for a frying
///     pan while lit, at the fuel's temperature. An empty hand snuffs it out (with no pan on it). Living things climb in
///     or are dragged in (dropped onto it or used on it in a grab, 1 s); climbing out takes 3 s and sets you alight if
///     it's burning. Destroyed or taken apart, everything inside comes out.
/// </summary>
public sealed class VgBarrelSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>
    ///     vg13 possible_fuels, in order: (reagent, max temperature, used a tick, O2 used, CO2 used (negative: given off),
    ///     % chance a tick to expose its tile to the flame).
    /// </summary>
    public static readonly (ProtoId<ReagentPrototype> Id, float MaxTemperature, float Rate, float O2, float Co2, float Unsafety)[] Fuels =
    {
        ("Plasma", 4500, 0.02f, 0.01f, 0, 0),
        ("glycerol", 1833.15f, 0.05f, 0.05f, -0.025f, 5),
        ("WeldingFuel", 3480, 0.1f, 0.2f, -0.2f, 25),
        ("Ethanol", 1833.15f, 0.1f, 0.08f, -0.04f, 10),
    };

    private const float MinOxygen = 0.1f;

    /// <summary>vg13 SMALL_FLAME.</summary>
    private const float SmallFlame = 25;

    private static readonly SoundSpecifier FireSound = new SoundCollectionSpecifier("VgComfyFire");

    /// <summary>vg13 container_resist() out of a burning barrel: 10 burn and a fire stack.</summary>
    private static readonly DamageSpecifier ExitBurn = new() { DamageDict = { ["Burn"] = 10 } };

    /// <summary>vg13 exiting: who's climbing out.</summary>
    private readonly HashSet<EntityUid> _exiting = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCauldronComponent, VgCauldronDismantleDoAfterEvent>(OnDismantle);

        SubscribeLocalEvent<VgBarrelComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgBarrelComponent, MapInitEvent>((uid, comp, _) => UpdateVisuals((uid, comp)));
        SubscribeLocalEvent<VgBarrelComponent, InteractUsingEvent>(OnBarrelInteractUsing,
            after: new[] { typeof(VgPanSystem) }, before: new[] { typeof(VgCookingMachineSystem) });
        SubscribeLocalEvent<VgBarrelComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgBarrelComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgBarrelComponent, VgBarrelEnterDoAfterEvent>(OnEnterDoAfter);
        SubscribeLocalEvent<VgBarrelComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
        SubscribeLocalEvent<VgBarrelComponent, VgBarrelExitDoAfterEvent>(OnExitDoAfter);
        SubscribeLocalEvent<VgBarrelComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<VgBarrelComponent, VgCooktopCanCookEvent>(OnCanCook);
        SubscribeLocalEvent<VgBarrelComponent, IsHotEvent>((_, comp, args) => args.IsHot |= comp.Burning);
        SubscribeLocalEvent<VgBarrelComponent, VgKickObjectEvent>(OnKicked);
    }

    /// <summary>
    ///     vg13 barrel kick_act(): the structure kick (a clang, and it's knocked a tile away if it isn't bolted down),
    ///     then what's in it spills on the floor and whoever's inside tumbles out.
    /// </summary>
    private void OnKicked(Entity<VgBarrelComponent> ent, ref VgKickObjectEvent args)
    {
        args.Handled = true;
        var user = args.User;
        _audio.PlayPvs(KickSound, ent);
        _vgPopup.Visible(user, Loc.GetString("vg-barrel-kick", ("user", user), ("barrel", ent.Owner)),
            Loc.GetString("vg-barrel-kick-self", ("barrel", ent.Owner)), null);

        if (TryComp<VgCauldronComponent>(ent, out var cauldron))
            Dump((ent, cauldron));
        if (_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            _container.EmptyContainer(container, true, _transform.GetMoverCoordinates(ent));

        // vg13 /obj/structure/kick_act(): Move(get_step(loc, get_dir(H, src))).
        if (!Transform(ent).Anchored)
        {
            var away = _transform.GetWorldPosition(ent) - _transform.GetWorldPosition(user);
            if (away.LengthSquared() > 0.01f)
                _throwing.TryThrow(ent, Vector2.Normalize(away), 4f, playSound: false, doSpin: false);
        }
    }

    private static readonly SoundSpecifier KickSound = new SoundPathSpecifier("/Audio/_VG/Effects/grillehit.ogg");

    // ---------------------------------------------------------------- cauldrons

    private void OnDismantle(Entity<VgCauldronComponent> ent, ref VgCauldronDismantleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        Dump(ent);
        _vgPopup.Self(args.User, Loc.GetString("vg-cauldron-dismantle-done", ("cauldron", ent.Owner)), null);
        _stack.SpawnMultipleAtPosition(ent.Comp.Material, ent.Comp.MaterialAmount, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    /// <summary>vg13 dump_reagents(): what's inside splashes on the floor.</summary>
    public void Dump(Entity<VgCauldronComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out var solution) || solution.Volume <= 0)
            return;
        var spilled = _solutions.SplitSolution(soln.Value, solution.Volume);
        _puddle.TrySpillAt(ent, spilled, out _, sound: spilled.Volume > 10);
    }

    // ---------------------------------------------------------------- fire

    private void OnBarrelInteractUsing(Entity<VgBarrelComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgGrabItemComponent>(args.Used, out var grab))
        {
            args.Handled = true;
            StartEnter(ent, args.User, grab.Victim, args.Used);
            return;
        }

        var hot = new IsHotEvent();
        RaiseLocalEvent(args.Used, hot);
        if (!hot.IsHot)
            return;

        args.Handled = true;
        if (StartFire(ent))
        {
            _vgPopup.Visible(args.User, Loc.GetString("vg-barrel-ignites", ("user", args.User), ("barrel", ent.Owner), ("item", args.Used)),
                null, null);
        }
    }

    /// <summary>vg13 start_fire().</summary>
    public bool StartFire(Entity<VgBarrelComponent> ent)
    {
        if (!ent.Comp.CanBurn || ent.Comp.Burning)
            return false;

        if (!HasOxygen(ent))
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-barrel-no-oxygen-ignite", ("barrel", ent.Owner)), null, null);
            return false;
        }

        if (CurrentFuel(ent) == null)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-barrel-no-fuel-ignite", ("barrel", ent.Owner)), null, null);
            return false;
        }

        SetBurning(ent, true);
        return true;
    }

    /// <summary>vg13 attack_hand(): an empty hand snuffs it out, unless a pan's on it.</summary>
    private void OnInteractHand(Entity<VgBarrelComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Burning || CompOrNull<VgCooktopComponent>(ent)?.Vessel != null)
            return;
        args.Handled = true;
        _vgPopup.Visible(args.User, Loc.GetString("vg-barrel-snuff-others", ("user", args.User), ("barrel", ent.Owner)),
            Loc.GetString("vg-barrel-snuff-self", ("barrel", ent.Owner)), null);
        SetBurning(ent, false);
    }

    private void SetBurning(Entity<VgBarrelComponent> ent, bool burning)
    {
        ent.Comp.Burning = burning;
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        Dirty(ent);
        UpdateVisuals(ent);
    }

    private void UpdateVisuals(Entity<VgBarrelComponent> ent)
    {
        _appearance.SetData(ent, VgBarrelVisuals.Burning, ent.Comp.Burning);
        _light.SetEnabled(ent, ent.Comp.Burning);
    }

    private void OnCanCook(Entity<VgBarrelComponent> ent, ref VgCooktopCanCookEvent args)
    {
        if (!ent.Comp.Burning)
            args.Cancelled = true;
    }

    private bool HasOxygen(EntityUid uid)
    {
        var air = _atmos.GetContainingMixture(uid, excite: true);
        return air != null && air.GetMoles(Gas.Oxygen) * Atmospherics.CellVolume / air.Volume >= MinOxygen;
    }

    private int? CurrentFuel(Entity<VgBarrelComponent> ent)
    {
        if (!TryComp<VgCauldronComponent>(ent, out var cauldron) ||
            !_solutions.TryGetSolution(ent.Owner, cauldron.Solution, out _, out var solution))
        {
            return null;
        }

        for (var i = 0; i < Fuels.Length; i++)
        {
            if (solution.GetReagentQuantity(new ReagentId(Fuels[i].Id, null)) > 0)
                return i;
        }

        return null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgBarrelComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Burning || now < comp.NextTick)
                continue;
            comp.NextTick = now + comp.Interval;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 barrel process(): one tick burning.</summary>
    public void Process(Entity<VgBarrelComponent> ent)
    {
        var air = _atmos.GetContainingMixture(ent.Owner, excite: true);
        if (air == null || air.GetMoles(Gas.Oxygen) * Atmospherics.CellVolume / air.Volume < MinOxygen)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-barrel-no-oxygen", ("barrel", ent.Owner)), null, null);
            SetBurning(ent, false);
            return;
        }

        // vg13: playsound(src, pick(comfyfire), oxygen density / MOLES_CELLSTANDARD, 1).
        var gain = MathF.Max(0.01f, air.GetMoles(Gas.Oxygen) * Atmospherics.CellVolume / air.Volume / Atmospherics.MolesCellStandard);
        _audio.PlayPvs(FireSound, ent, AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(gain)).WithVariation(0.05f).WithMaxDistance(5));

        if (CurrentFuel(ent) is not { } index ||
            !TryComp<VgCauldronComponent>(ent, out var cauldron) ||
            !_solutions.TryGetSolution(ent.Owner, cauldron.Solution, out var soln, out _))
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-barrel-no-fuel", ("barrel", ent.Owner)), null, null);
            SetBurning(ent, false);
            return;
        }

        var fuel = Fuels[index];
        _solutions.RemoveReagent(soln.Value, new ReagentId(fuel.Id, null), FixedPoint2.New(fuel.Rate));
        air.AdjustMoles(Gas.Oxygen, -MathF.Min(fuel.O2, air.GetMoles(Gas.Oxygen)));
        air.AdjustMoles(Gas.CarbonDioxide, -MathF.Min(fuel.Co2, air.GetMoles(Gas.CarbonDioxide)));

        if (TryComp<VgCooktopComponent>(ent, out var cooktop))
            cooktop.Temperature = fuel.MaxTemperature;

        var xform = Transform(ent);
        if (fuel.Unsafety > 0 && _random.Prob(fuel.Unsafety / 100) && xform.GridUid is { } grid)
        {
            var tile = _transform.GetGridOrMapTilePosition(ent, xform);
            _atmos.HotspotExpose(grid, tile, fuel.MaxTemperature, SmallFlame, ent, soh: true);
        }
    }

    // ---------------------------------------------------------------- climbing in and out

    private void OnDragDropTarget(Entity<VgBarrelComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        StartEnter(ent, args.User, args.Dragged, null);
    }

    private void StartEnter(Entity<VgBarrelComponent> ent, EntityUid user, EntityUid target, EntityUid? grab)
    {
        if (ent.Comp.Burning || !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(target) ||
            HasComp<Content.Shared.Silicons.Borgs.Components.BorgChassisComponent>(target) ||
            Transform(target).Anchored)
        {
            return;
        }

        if (target == user)
            _vgPopup.Self(user, Loc.GetString("vg-barrel-climb-start", ("barrel", ent.Owner)), null);
        else
            _vgPopup.Visible(user, Loc.GetString("vg-barrel-drag-start", ("user", user), ("target", target)), null, null,
                Content.Shared.Popups.PopupType.MediumCaution);

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.EnterTime, new VgBarrelEnterDoAfterEvent(), ent, target, grab)
        {
            BreakOnMove = true,
            NeedHand = target != user,
        });
    }

    private void OnEnterDoAfter(Entity<VgBarrelComponent> ent, ref VgBarrelEnterDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || ent.Comp.Burning)
            return;
        args.Handled = true;
        Enter(ent, target, args.Used);
    }

    /// <summary>vg13 enter_barrel().</summary>
    public bool Enter(Entity<VgBarrelComponent> ent, EntityUid target, EntityUid? grab = null)
    {
        if (grab is { } used && TryComp<VgGrabItemComponent>(used, out var grabItem) && grabItem.Victim == target)
            _grab.Release(grabItem.Grabber);

        var container = _container.EnsureContainer<Container>(ent, ent.Comp.Container);
        if (!_container.Insert(target, container))
            return false;
        _vgPopup.Self(target, Loc.GetString("vg-barrel-entered", ("barrel", ent.Owner)), null);
        return true;
    }

    /// <summary>vg13 container_resist(): moving or resisting starts climbing out (again to stop).</summary>
    private void OnRelayMovement(Entity<VgBarrelComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        var user = args.Entity;
        if (!_exiting.Add(user))
            return;

        _vgPopup.Visible(user, Loc.GetString("vg-barrel-exit-start", ("user", user), ("barrel", ent.Owner)), null, null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.ExitTime, new VgBarrelExitDoAfterEvent(), ent)
        {
            RequireCanInteract = false,
            NeedHand = false,
            BreakOnMove = false,
            BreakOnDamage = false,
        });
    }

    private void OnExitDoAfter(Entity<VgBarrelComponent> ent, ref VgBarrelExitDoAfterEvent args)
    {
        _exiting.Remove(args.User);
        if (args.Handled || args.Cancelled)
            return;
        args.Handled = true;
        Exit(ent, args.User);
    }

    /// <summary>Climbing out: burning, it sets you alight.</summary>
    public void Exit(Entity<VgBarrelComponent> ent, EntityUid user)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.Container, out var container) || !container.Contains(user))
            return;

        _container.Remove(user, container);
        if (ent.Comp.Burning)
        {
            _damageable.TryChangeDamage(user, ExitBurn);
            _flammable.AdjustFireStacks(user, 1, ignite: true);
            _vgPopup.Self(user, Loc.GetString("vg-barrel-exit-burning"), null);
        }

        _vgPopup.Self(user, Loc.GetString("vg-barrel-exited"), null);
    }

    /// <summary>vg13 Destroy(): everything inside comes out.</summary>
    private void OnTerminating(Entity<VgBarrelComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_container.TryGetContainer(ent, ent.Comp.Container, out var container))
            _container.EmptyContainer(container, true, _transform.GetMoverCoordinates(ent));
    }
}
