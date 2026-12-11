using Content.Server._VG.VGUI;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Server.Temperature.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared._VG.VGUI;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Audio;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Labels.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Temperature.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 /obj/machinery/atmospherics/unary/cryo_cell: its gas, what the cold does to the occupant, the beaker drip,
///     getting people in and out (with the body temperature regulation cycle) and the control panel.
/// </summary>
public sealed class VgCryoCellSystem : SharedVgCryoCellSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private GasCanisterSystem _canister = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NodeContainerSystem _nodes = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgSleeperSystem _sleeper = default!;
    [Dependency] private VgStatusSystem _status = default!;

    /// <summary>
    ///     vg13 config.health_threshold_dead.
    /// </summary>
    private const float MinHealth = -100;

    /// <summary>
    ///     vg13 CRYOXADONE and CLONEXADONE: while the occupant has a unit of either, the beaker waits.
    /// </summary>
    private static readonly string[] CryoMedicine = { "cryoxadone", "clonexadone" };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCryoCellComponent, AtmosDeviceUpdateEvent>(OnAtmosUpdate);

        SubscribeLocalEvent<VgCryoCellComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgCryoCellComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgCryoCellComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgCryoCellComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<VgCryoCellComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgCryoCellComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgInsideCryoCellComponent, AtmosExposedGetAirEvent>(OnGetAir);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCryoCellComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);

            if (comp.Ejecting && now >= comp.EjectAt)
            {
                comp.Ejecting = false;
                Dirty(uid, comp);
                BootContents(ent, true, comp.Ejector);
            }

            if (comp.SelfEjecting is { } self && now >= comp.SelfEjectAt)
            {
                comp.SelfEjecting = null;
                if (Occupant(uid) == self)
                    GoOut(ent, self);
            }

            if (now < comp.NextProcess)
                continue;

            comp.NextProcess = now + comp.ProcessInterval;
            Process(ent);
        }
    }

    #region Gas and the occupant

    /// <summary>
    ///     vg13's air_contents (200 L) is part of the pipe network: SS14 mixes it in each atmos tick.
    /// </summary>
    private void OnAtmosUpdate(Entity<VgCryoCellComponent> ent, ref AtmosDeviceUpdateEvent args)
    {
        if (!TryComp<VgCryoCellAirComponent>(ent, out var air) ||
            !_nodes.TryGetNode(ent.Owner, ent.Comp.PortName, out PipeNode? port))
        {
            return;
        }

        _atmos.React(air.Air, port);
        if (port.NodeGroup is PipeNet { NodeCount: > 1 } net)
            _canister.MixContainerWithPipeNet(air.Air, net.Air);
    }

    /// <summary>
    ///     vg13 node1: the cell has a pipe to draw from.
    /// </summary>
    public bool Connected(Entity<VgCryoCellComponent> ent)
    {
        return _nodes.TryGetNode(ent.Owner, ent.Comp.PortName, out PipeNode? port) &&
               port.NodeGroup is PipeNet { NodeCount: > 1 };
    }

    public GasMixture? Air(EntityUid uid)
    {
        return CompOrNull<VgCryoCellAirComponent>(uid)?.Air;
    }

    /// <summary>
    ///     vg13 return_air(): the occupant's surroundings are the cell's gas.
    /// </summary>
    private void OnGetAir(Entity<VgInsideCryoCellComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || Air(Transform(ent).ParentUid) is not { } air)
            return;

        args.Gas = air;
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 process().
    /// </summary>
    private void Process(Entity<VgCryoCellComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        if (_light.TryGetLight(ent, out var light))
            _light.SetEnabled(ent, powered, light);

        if (!powered && ent.Comp.On)
            SetOn(ent, false);

        if (!Connected(ent))
            return;

        if (!ent.Comp.On)
        {
            UpdateUi(ent);
            return;
        }

        if (Occupant(ent) is { } occupant && !_mobState.IsDead(occupant))
            ProcessOccupant(ent, occupant);

        HeatGasContents(ent);
        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 process_occupant().
    /// </summary>
    private void ProcessOccupant(Entity<VgCryoCellComponent> ent, EntityUid occupant)
    {
        if (Air(ent) is not { } air || air.TotalMoles < 10)
            return;

        ModifyOccupantBodyTemperature(ent, occupant);

        var temperature = BodyTemperature(occupant);
        if (temperature is { } t && t < Atmospherics.T0C)
        {
            _status.Sleep(occupant, MathF.Max(5, 1 / t * 2000));
            _status.Paralyse(occupant, MathF.Max(5, 1 / t * 3000));

            // vg13 heals a point of oxygen damage either way.
            var heal = new DamageSpecifier();
            heal.DamageDict["Oxygen"] = -1;

            // Severe damage heals much slower without the proper chemicals.
            var healBrute = 0f;
            var healBurn = 0f;
            if (t < 225)
            {
                var damage = Damage(occupant);
                var tox = damage.GetValueOrDefault("Toxin");
                if (tox > 0)
                    heal.DamageDict["Toxin"] = MathF.Max(-1, -20 / tox);

                var brute = damage.GetValueOrDefault("Brute");
                var burn = damage.GetValueOrDefault("Burn");
                healBrute = brute > 0 ? MathF.Min(1, 20 / brute) : 0;
                healBurn = burn > 0 ? MathF.Min(1, 20 / burn) : 0;
            }

            _damageable.TryChangeDamage(occupant, heal, true, false);

            // vg13 heal_organ_damage().
            if (healBrute > 0 || healBurn > 0)
            {
                if (TryComp<VgBodyComponent>(occupant, out var body))
                {
                    _body.HealOverallDamage((occupant, body), healBrute, healBurn);
                }
                else
                {
                    var wounds = new DamageSpecifier();
                    wounds.DamageDict["Brute"] = -healBrute;
                    wounds.DamageDict["Burn"] = -healBurn;
                    _damageable.TryChangeDamage(occupant, wounds, true, false);
                }
            }
        }

        if (Beaker(ent) is not { } beaker)
            return;

        foreach (var medicine in CryoMedicine)
        {
            if (_sleeper.Amount(occupant, medicine) >= 1)
                return;
        }

        if (!TryComp<FitsInDispenserComponent>(beaker, out var fits) ||
            !_solutions.TryGetSolution(beaker, fits.Solution, out var solution, out _) ||
            !HasComp<BloodstreamComponent>(occupant))
        {
            return;
        }

        var drip = _solutions.SplitSolution(solution.Value, FixedPoint2.New(1));
        if (drip.Volume > 0)
            _bloodstream.TryAddToBloodstream(occupant, drip);
    }

    /// <summary>
    ///     vg13 modify_occupant_bodytemp(): the occupant takes the gas's temperature as far as the heat capacities allow;
    ///     while ejecting, they're brought 60% of the way back to 37 C instead.
    /// </summary>
    private void ModifyOccupantBodyTemperature(Entity<VgCryoCellComponent> ent, EntityUid occupant)
    {
        if (BodyTemperature(occupant) is not { } temperature || Air(ent) is not { } air)
            return;

        if (!ent.Comp.Ejecting)
        {
            var heatCapacity = _atmos.GetHeatCapacity(air, false);
            temperature += (air.Temperature - temperature) *
                           (1 - ent.Comp.HeatCapacity / (ent.Comp.HeatCapacity + heatCapacity));
        }
        else
        {
            temperature += (Atmospherics.T0C + 37 - temperature) * 0.6f;
        }

        _temperature.VgSetTemperature(occupant, temperature);
    }

    /// <summary>
    ///     vg13 heat_gas_contents(): the cell itself pulls its gas toward 20 C.
    /// </summary>
    private void HeatGasContents(Entity<VgCryoCellComponent> ent)
    {
        if (Air(ent) is not { } air || air.TotalMoles < 1)
            return;

        var heatCapacity = _atmos.GetHeatCapacity(air, false);
        var combined = ent.Comp.HeatCapacity + heatCapacity;
        if (combined > 0)
            air.Temperature = (Atmospherics.T20C * ent.Comp.HeatCapacity + heatCapacity * air.Temperature) / combined;
    }

    public float? BodyTemperature(EntityUid uid)
    {
        return CompOrNull<TemperatureComponent>(uid)?.Temperature;
    }

    private Dictionary<string, float> Damage(EntityUid uid)
    {
        var result = new Dictionary<string, float>();
        foreach (var (type, value) in _damageable.GetAllDamage(uid).DamageDict)
        {
            result[type] = value.Float();
        }

        return result;
    }

    #endregion

    #region Getting in and out

    private void OnInserted(Entity<VgCryoCellComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == VgCryoCellComponent.ContainerId)
            EnsureComp<VgInsideCryoCellComponent>(args.Entity);

        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    private void OnRemoved(Entity<VgCryoCellComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == VgCryoCellComponent.ContainerId)
        {
            RemCompDeferred<VgInsideCryoCellComponent>(args.Entity);
            if (ent.Comp.SelfEjecting == args.Entity)
                ent.Comp.SelfEjecting = null;
        }

        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    private void OnTerminating(Entity<VgCryoCellComponent> ent, ref EntityTerminatingEvent args)
    {
        Containers.EmptyContainer(Slot(ent), force: true);
        Containers.EmptyContainer(BeakerSlot(ent), force: true);
    }

    /// <summary>
    ///     vg13 MouseDropTo().
    /// </summary>
    protected override void MouseDropTo(Entity<VgCryoCellComponent> ent, EntityUid target, EntityUid user)
    {
        if (!_interaction.InRangeUnobstructed(user, target) || !_interaction.InRangeUnobstructed(user, ent.Owner) ||
            !_actionBlocker.CanInteract(user, ent) || Containers.IsEntityInContainer(target))
        {
            return;
        }

        PutMob(ent, target, user);
    }

    /// <summary>
    ///     vg13 attackby() with a grab.
    /// </summary>
    protected override void InsertGrabbed(Entity<VgCryoCellComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
        var victim = grab.Comp.Victim;
        if (PutMob(ent, victim, user))
            _grab.Release(grab.Comp.Grabber);
    }

    /// <summary>vg13 conveyor_act(): a living mob lying on the belt is put in (or one with clone damage).</summary>
    private void OnConveyorAct(Entity<VgCryoCellComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(args.Item) || !(EntityManager.System<Content.Shared.Standing.StandingStateSystem>().IsDown(args.Item) || EntityManager.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(args.Item).DamageDict.GetValueOrDefault("Clone") > 0))
            return;
        args.Handled = PutMob(ent, args.Item, null);
    }

    /// <summary>
    ///     vg13 put_mob().
    /// </summary>
    public bool PutMob(Entity<VgCryoCellComponent> ent, EntityUid target, EntityUid? user)
    {
        if (Occupant(ent) != null)
        {
            if (user != null)
                Chat(user.Value, Loc.GetString("vg-cryo-occupied"));
            return false;
        }

        if (!Fits(target))
        {
            if (user != null)
                Chat(user.Value, Loc.GetString("vg-cryo-cant-handle"));
            return false;
        }

        if (Transform(target).Anchored)
            return false;

        if (user is { } u && !HasComp<HandsComponent>(u))
            return false;

        if (!Connected(ent))
        {
            if (user != null)
                Chat(user.Value, Loc.GetString("vg-cryo-not-connected"));
            return false;
        }

        if (user != null)
            _grab.Release(user.Value);
        _grab.Release(target);

        // vg13 drops what they hold, so it doesn't bob around in the tube with them.
        if (TryComp<HandsComponent>(target, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((target, hands)))
            {
                _hands.TryDrop((target, hands), held, checkActionBlocker: false);
            }
        }

        if (!Containers.Insert(target, Slot(ent)))
            return false;

        var health = _sleeper.Health(target);
        if (health > MinHealth && (health < 0 || _status.IsAsleep(target)))
            Chat(target, Loc.GetString("vg-cryo-cold-liquid"));

        _flammable.Extinguish(target);

        string message;
        if (user == null)
            message = Loc.GetString("vg-cryo-placed", ("target", Who(target)), ("cell", Name(ent)));
        else if (user == target)
            message = Loc.GetString("vg-cryo-climbs-in", ("user", Who(target)), ("cell", Name(ent)));
        else
            message = Loc.GetString("vg-cryo-places", ("user", Who(user.Value)), ("target", Who(target)), ("cell", Name(ent)));
        _vgPopup.Visible(ent, VgHtml.ToMarkup(message), null, null);
        return true;
    }

    /// <summary>
    ///     vg13 verb/move_inside(): it calls put_mob(usr) with no user, so it says you were placed in.
    /// </summary>
    protected override void MoveInside(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
        if (!_actionBlocker.CanInteract(user, ent) || !_mobState.IsAlive(user) || _status.IsParalysed(user) ||
            _status.IsAsleep(user) || !_power.IsPowered(ent.Owner))
        {
            return;
        }

        PutMob(ent, user, null);
    }

    /// <summary>
    ///     vg13 AltClick() and verb/move_eject(): the occupant waits thirty seconds; anyone else gets them out.
    /// </summary>
    protected override void AltEject(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
        if (Occupant(ent) == user)
        {
            if (_mobState.IsDead(user) || ent.Comp.SelfEjecting != null)
                return;

            Chat(user, Loc.GetString("vg-cryo-release-sequence"));
            ent.Comp.SelfEjecting = user;
            ent.Comp.SelfEjectAt = _timing.CurTime + ent.Comp.SelfEjectDelay;
            return;
        }

        if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || _status.IsAsleep(user))
            return;

        GoOut(ent, user);
    }

    /// <summary>
    ///     vg13 relaymove(): an occupant who's conscious swims out.
    /// </summary>
    protected override void RelayMove(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
        if (_sleeper.Stat(user) != 0)
            return;

        GoOut(ent, user);
    }

    /// <summary>
    ///     vg13 go_out(): a cold occupant goes through the 4 second regulation cycle first.
    /// </summary>
    public bool GoOut(Entity<VgCryoCellComponent> ent, EntityUid? ejector)
    {
        if (Slot(ent).ContainedEntity == null || ent.Comp.Ejecting)
            return false;

        var occupant = Occupant(ent);
        if (occupant == null || BodyTemperature(occupant.Value) is not { } t || t > Atmospherics.T0C + 31)
        {
            BootContents(ent, false, ejector);
            return true;
        }

        ent.Comp.Ejecting = true;
        ent.Comp.EjectAt = _timing.CurTime + ent.Comp.EjectDelay;
        ent.Comp.Ejector = ejector;
        Dirty(ent);
        _audio.PlayPvs(ent.Comp.HissSound, ent);
        ModifyOccupantBodyTemperature(ent, occupant.Value);
        UpdateUi(ent);
        return true;
    }

    /// <summary>
    ///     vg13 boot_contents().
    /// </summary>
    private void BootContents(Entity<VgCryoCellComponent> ent, bool regulateTemperature, EntityUid? ejector)
    {
        var exit = Output(ent);
        var occupant = Occupant(ent);
        Containers.EmptyContainer(Slot(ent), force: true, destination: exit);

        if (occupant is { } o && regulateTemperature && BodyTemperature(o) is { } t && t < Atmospherics.T0C + 34.5f)
            _temperature.VgSetTemperature(o, Atmospherics.T0C + 34.5f);
    }

    /// <summary>
    ///     vg13 get_output() and check_output(): south, else southwest or southeast, else the cell's own tile.
    /// </summary>
    public EntityCoordinates Output(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return xform.Coordinates;

        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        foreach (var offset in new[] { new Vector2i(0, -1), new Vector2i(-1, -1), new Vector2i(1, -1) })
        {
            var target = tile + offset;
            if (!_map.TryGetTileRef(gridUid, grid, target, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            if (!_turf.IsTileBlocked(tileRef, CollisionGroup.Impassable))
                return _map.GridTileToLocal(gridUid, grid, target);
        }

        return _map.GridTileToLocal(gridUid, grid, tile);
    }

    #endregion

    #region Beaker

    /// <summary>
    ///     vg13 attackby() with a glass reagent container: it swaps with the beaker already inside.
    /// </summary>
    protected override void InsertBeaker(Entity<VgCryoCellComponent> ent, EntityUid user, EntityUid beaker)
    {
        if (Beaker(ent) is { } old)
        {
            Containers.Remove(old, BeakerSlot(ent));
            _hands.PickupOrDrop(user, old);
        }

        if (TryComp<ItemComponent>(beaker, out var item) &&
            _item.GetSizePrototype(item.Size) > _item.GetSizePrototype("Small"))
        {
            Chat(user, Loc.GetString("vg-cryo-beaker-too-big", ("beaker", Name(beaker))));
            return;
        }

        if (!_hands.TryDrop(user, beaker) || !Containers.Insert(beaker, BeakerSlot(ent)))
            return;

        _vgPopup.Visible(ent,
            VgHtml.ToMarkup(Loc.GetString("vg-cryo-beaker-added", ("user", Who(user)), ("beaker", Name(beaker)), ("cell", Name(ent)))),
            VgHtml.ToMarkup(Loc.GetString("vg-cryo-beaker-added-self", ("beaker", Name(beaker)), ("cell", Name(ent)))),
            null);
        UpdateVisuals(ent);
    }

    /// <summary>
    ///     vg13 verb/remove_beaker() and CtrlClick().
    /// </summary>
    protected override void RemoveBeakerVerb(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
        if (Occupant(ent) == user || !_actionBlocker.CanInteract(user, ent))
            return;

        Detach(ent);
    }

    /// <summary>
    ///     vg13 detach(): the beaker goes on the tile south of the cell.
    /// </summary>
    public void Detach(Entity<VgCryoCellComponent> ent)
    {
        if (Beaker(ent) is not { } beaker)
            return;

        var xform = Transform(ent);
        var south = xform.Coordinates.Offset(new System.Numerics.Vector2(0, -1));
        Containers.Remove(beaker, BeakerSlot(ent), destination: south);
        UpdateVisuals(ent);
    }

    public float BeakerVolume(EntityUid uid)
    {
        if (Beaker(uid) is not { } beaker || !TryComp<FitsInDispenserComponent>(beaker, out var fits) ||
            !_solutions.TryGetSolution(beaker, fits.Solution, out _, out var solution))
        {
            return 0;
        }

        return solution.Volume.Float();
    }

    #endregion

    #region Panel and visuals

    protected override void Show(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
        if (Occupant(ent) == user || !_actionBlocker.CanInteract(user, ent))
            return;

        _vgui.Open(ent, user);
    }

    public void SetOn(Entity<VgCryoCellComponent> ent, bool on)
    {
        ent.Comp.On = on;
        Dirty(ent);
        _ambient.SetAmbience(ent, on);
        UpdateVisuals(ent);
        UpdateUi(ent);
    }

    /// <summary>vg13 Topic(): switchOn, switchOff, ejectOccupant and ejectBeaker, not from inside.</summary>
    private void OnVgUiAction(Entity<VgCryoCellComponent> ent, ref VgUiActionEvent args)
    {
        if (Occupant(ent) == args.Actor)
            return;

        switch (args.Action)
        {
            case "switchOn":
            case "switchOff":
                SetOn(ent, args.Action == "switchOn");
                break;
            case "ejectOccupant":
                GoOut(ent, args.Actor);
                break;
            case "ejectBeaker":
                Detach(ent);
                break;
        }
    }

    /// <summary>
    ///     vg13 handle_update_icon(): the lid, the occupant's health monitor and the "no mix" light.
    /// </summary>
    public void UpdateVisuals(Entity<VgCryoCellComponent> ent)
    {
        var on = ent.Comp.On;
        _appearance.SetData(ent, VgCryoCellVisuals.On, on);
        _appearance.SetData(ent, VgCryoCellVisuals.NoMix, on && BeakerVolume(ent) <= 0);
        _appearance.SetData(ent, VgCryoCellVisuals.Monitor, on && Occupant(ent) is { } occupant ? Monitor(occupant) : string.Empty);
    }

    /// <summary>
    ///     vg13's moverlay states; the inset mask is baked into one state per pixel shift.
    /// </summary>
    public string Monitor(EntityUid occupant)
    {
        if (_mobState.IsDead(occupant) || TryComp<VgBodyComponent>(occupant, out var body) && !body.Organs.ContainsKey(VgOrgans.Brain))
            return "moverlay_dead";

        var health = _sleeper.Health(occupant);
        var ratio = health / VgSleeperSystem.MaxHealth;
        if (ratio >= 1)
            return "moverlay_full";

        var shift = Math.Clamp((int) MathF.Round(MathF.Max(3, 3 + 14 * MathF.Abs(ratio))), 3, 17);
        return ratio switch
        {
            >= 0 => $"moverlay_health_{shift}",
            >= -1 => $"moverlay_crit_{shift}",
            _ => "moverlay_dead",
        };
    }

    public void UpdateUi(Entity<VgCryoCellComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 ui_interact()'s data for cryo.tmpl, with its field names.</summary>
    private void OnVgUiData(Entity<VgCryoCellComponent> ent, ref VgUiDataEvent args)
    {
        var cellTemperature = Air(ent)?.Temperature ?? Atmospherics.T20C;
        var data = new Dictionary<string, object?>
        {
            ["isOperating"] = ent.Comp.On,
            ["ejecting"] = ent.Comp.Ejecting,
            ["hasOccupant"] = false,
            ["hasContents"] = Slot(ent).ContainedEntity != null,
            ["cellTemperature"] = cellTemperature,
            // vg13: above 0 C bad, above 225 K average.
            ["cellTemperatureStatus"] = cellTemperature > Atmospherics.T0C ? "bad" : cellTemperature > 225 ? "average" : "good",
            ["occupantTemperatureStatus"] = "bad",
            ["isBeakerLoaded"] = false,
        };

        if (Occupant(ent) is { } occupant)
        {
            var damage = Damage(occupant);
            var body = BodyTemperature(occupant) ?? 0;
            data["hasOccupant"] = true;
            data["occupant"] = new Dictionary<string, object>
            {
                ["name"] = Identity.Name(occupant, EntityManager),
                ["stat"] = _sleeper.Stat(occupant),
                ["health"] = _sleeper.Health(occupant),
                ["maxHealth"] = VgSleeperSystem.MaxHealth,
                ["minHealth"] = MinHealth,
                ["bruteLoss"] = damage.GetValueOrDefault("Brute"),
                ["oxyLoss"] = damage.GetValueOrDefault("Oxygen"),
                ["toxLoss"] = damage.GetValueOrDefault("Toxin"),
                ["fireLoss"] = damage.GetValueOrDefault("Burn"),
                ["bodyTemperature"] = body,
            };
            // vg13: cryoxadone works at 170 K and under; above 31 C a regulation cycle comes before ejection.
            data["occupantTemperatureStatus"] = body <= 170 ? "good" : body <= Atmospherics.T0C + 31 ? "average" : "bad";
        }

        if (Beaker(ent) is { } beaker)
        {
            data["isBeakerLoaded"] = true;
            data["beakerLabel"] = CompOrNull<LabelComponent>(beaker)?.CurrentLabel;
            data["beakerVolume"] = BeakerVolume(ent);
        }

        args.Data = data;
    }

    #endregion

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }

    private new string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }
}

/// <summary>
///     vg13 cryo cell air_contents: 200 litres, mixed with the pipe network.
/// </summary>
[RegisterComponent]
public sealed partial class VgCryoCellAirComponent : Component
{
    [DataField]
    public GasMixture Air = new(200f) { Temperature = Atmospherics.T20C };
}
