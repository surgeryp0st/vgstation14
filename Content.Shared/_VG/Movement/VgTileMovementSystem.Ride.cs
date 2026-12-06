using Content.Shared._VG.Slip;
using Content.Shared.Buckle;
using Content.Shared.Conveyor;
using Content.Shared.Hands.Components;
using Content.Shared.Hands;
using Content.Shared.Popups;
using Content.Shared.Slippery;
using Content.Shared.Vehicle;
using Content.Shared.Physics.Controllers;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 movement of what mobs ride and stand on: vehicles (code/game/objects/structures/vehicles/vehicle.dm
///     relaymove()) step a tile at their own delay carrying the rider, office chairs scoot and swivel
///     (<see cref="VgOfficeChairComponent"/>), and conveyors (code/modules/recycling/conveyor2.dm process()) step what's
///     on them a tile every 0.7 s. Plain chairs and beds don't move: SS14 already stops buckled mobs moving.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    /// <summary>
    ///     vg13 SS_WAIT_FAST_MACHINERY: conveyors move things a tile every 7 deciseconds.
    /// </summary>
    public static readonly TimeSpan ConveyorDelay = TimeSpan.FromSeconds(0.7);

    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private Content.Shared.Vehicle.Systems.VehicleSystem _vehicle = default!;

    private TimeSpan _nextConveyor;
    private readonly HashSet<EntityUid> _conveyed = new();
    private readonly HashSet<EntityUid> _onBelt = new();
    private readonly HashSet<EntityUid> _beltTarget = new();

    /// <summary>vg13 conveyor will_move: at most 25 things a belt a tick.</summary>
    public const int ConveyorMaxMoved = 25;

    /// <summary>
    ///     Whether a conveyor moves this the vg13 way (a tile at a time): anything loose lying on a grid. SS14's
    ///     conveyor push skips these (<c>// VG</c> in <c>SharedConveyorController</c>).
    /// </summary>
    public bool ConveysOnTiles(EntityUid uid, TransformComponent? xform = null)
    {
        if (!_enabled || !Resolve(uid, ref xform, false) || xform.Anchored || xform.GridUid is not { } grid || xform.ParentUid != grid)
            return false;

        return TryComp<PhysicsComponent>(uid, out var body) && body.BodyType != Robust.Shared.Physics.BodyType.Static;
    }

    private void InitializeRide()
    {
        SubscribeLocalEvent<VgVehicleComponent, VehicleCanRunEvent>(OnKeyedCanRun,
            after: [typeof(Content.Shared.Vehicle.Systems.VehicleSystem)]);
        SubscribeLocalEvent<VehicleOperatorComponent, DidEquipHandEvent>((uid, op, _) => RefreshKeyed(op));
        SubscribeLocalEvent<VehicleOperatorComponent, DidUnequipHandEvent>((uid, op, _) => RefreshKeyed(op));
    }

    /// <summary>
    ///     vg13 check_key(): the key works in the ignition or in one of the driver's hands.
    /// </summary>
    private void OnKeyedCanRun(Entity<VgVehicleComponent> ent, ref VehicleCanRunEvent args)
    {
        if (args.CanRun || !TryComp<GenericKeyedVehicleComponent>(ent, out var keyed) ||
            !TryComp<VehicleComponent>(ent, out var vehicle) || vehicle.Operator is not { } driver)
        {
            return;
        }

        var whitelist = EntityManager.System<Content.Shared.Whitelist.EntityWhitelistSystem>();
        var keys = keyed.KeyWhitelist;
        foreach (var held in _hands.EnumerateHeld(driver))
        {
            if (whitelist.IsWhitelistPass(keys, held))
            {
                args.CanRun = true;
                return;
            }
        }
    }

    private void RefreshKeyed(VehicleOperatorComponent op)
    {
        if (_timing.ApplyingState || op.Vehicle is not { } vehicle || !HasComp<GenericKeyedVehicleComponent>(vehicle))
            return;

        _vehicle.RefreshCanRun(vehicle);
    }

    /// <summary>
    ///     vg13 vehicle getMovementDelay() as a step time, or null when the rider can't move it.
    /// </summary>
    private TimeSpan? VehicleDelay(EntityUid uid, VgVehicleComponent vehicle)
    {
        var delay = vehicle.MovementDelay;
        if (vehicle.Wheelchair)
        {
            var rider = CompOrNull<VehicleComponent>(uid)?.Operator;
            var hands = rider is { } r ? WheelchairHands(r) : 0;
            if (hands <= 0)
            {
                if (rider != null && _net.IsServer && _timing.CurTime >= vehicle.LastWarn + TimeSpan.FromSeconds(1))
                {
                    vehicle.LastWarn = _timing.CurTime;
                    _vgPopup.Self(rider.Value, Loc.GetString("vg-wheelchair-no-hands", ("chair", uid)), null, PopupType.SmallCaution);
                }

                return null;
            }

            delay *= 4f / hands;
        }

        return Quantize(TimeSpan.FromSeconds(delay / 10));
    }

    /// <summary>
    ///     vg13 wheelchair check_hands(): 2 for each empty hand, 1 for each holding something, at most 4. A missing hand
    ///     counts nothing.
    /// </summary>
    public int WheelchairHands(EntityUid rider)
    {
        if (!TryComp<HandsComponent>(rider, out var hands))
            return 0;

        var count = _hands.GetHandCount((rider, hands));
        return Math.Clamp(count + _hands.CountFreeHands((rider, hands)), 0, 4);
    }

    /// <summary>
    ///     vg13 office chair relaymove(): scooting on lube throws the rider off onto it.
    /// </summary>
    private bool LubeThrowsRider(EntityUid chair, EntityUid rider, TransformComponent xform)
    {
        if (!_net.IsServer || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        _onBelt.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, here, _onBelt, gridComp: grid);
        foreach (var other in _onBelt)
        {
            if (!TryComp<SlipperyComponent>(other, out var slippery) || _vgSlip.KindOf(other) != VgSlipKind.Lube)
                continue;

            _buckle.Unbuckle(rider, null);
            _vgSlip.TrySlip(other, slippery, rider);
            return true;
        }

        return false;
    }

    private void OnVehicleMapInit(Entity<VehicleComponent> ent, ref MapInitEvent args)
    {
        EnsureComp<VgTileMoverComponent>(ent);
        EnsureComp<VgGlideComponent>(ent);
        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetSleepingAllowed(ent, body, false);
    }

    /// <summary>
    ///     vg13 office chair relaymove(): forwards slowly, backwards faster still facing forwards, sideways swivels.
    /// </summary>
    public void OfficeChairMove(EntityUid chair, VgTileMoverComponent tile, TransformComponent xform, Direction dir, bool weightless)
    {
        var rider = CompOrNull<VehicleComponent>(chair)?.Operator;
        if (rider == null || _mobState.IsIncapacitated(rider.Value) || Delay(rider.Value, false) is not { } riderDelay)
            return;

        if (weightless && !CanPushOff(chair))
            return;

        if (LubeThrowsRider(chair, rider.Value, xform))
            return;

        var facing = xform.LocalRotation.GetCardinalDir();
        var now = _timing.CurTime;
        if (dir == facing)
        {
            var delay = riderDelay * 6;
            tile.NextMove = now + delay;
            Dirty(chair, tile);
            Step(chair, dir, delay);
        }
        else if (dir == facing.GetOpposite())
        {
            var delay = riderDelay * 3;
            tile.NextMove = now + delay;
            Dirty(chair, tile);
            Step(chair, dir, delay);
            // Faces away from where it's going.
            _transform.SetLocalRotation(chair, facing.ToAngle(), xform);
        }
        else
        {
            // Swivels to face it: vg13 delayNextMove(1).
            tile.NextMove = now + TickLag * 3;
            Dirty(chair, tile);
            _transform.SetLocalRotation(chair, dir.ToAngle(), xform);
        }
    }

    /// <summary>
    ///     vg13 conveyor process(): every 0.7 s each running conveyor steps everything loose on it a tile its way: mobs,
    ///     vehicles and items alike. Server-side.
    /// </summary>
    private void UpdateConveyors()
    {
        if (_net.IsClient || !_enabled)
            return;

        var now = _timing.CurTime;
        if (now < _nextConveyor)
            return;
        _nextConveyor = now + ConveyorDelay;

        var conveyorSys = EntityManager.System<SharedConveyorController>();
        _conveyed.Clear();
        var query = EntityQueryEnumerator<ConveyorComponent, TransformComponent>();
        while (query.MoveNext(out var conveyorUid, out var conveyor, out var conveyorXform))
        {
            if (!conveyorSys.CanRun(conveyor) || conveyorXform.GridUid is not { } gridUid ||
                !TryComp<MapGridComponent>(gridUid, out var grid))
            {
                continue;
            }

            var angle = _transform.GetWorldRotation(conveyorXform) + conveyor.Angle;
            if (conveyor.State == ConveyorState.Reverse)
                angle += Math.PI;
            var dir = angle.ToWorldVec().GetDir();
            var tile = _map.LocalToTile(gridUid, grid, conveyorXform.Coordinates);

            // Its own set: stepping uses _candidates.
            _onBelt.Clear();
            _lookup.GetLocalEntitiesIntersecting(gridUid, tile, _onBelt, gridComp: grid);
            // vg13 conveyor_act(): what the belt points into (machines) may take things in instead.
            _beltTarget.Clear();
            _lookup.GetLocalEntitiesIntersecting(gridUid, tile + dir.ToIntVec(), _beltTarget, gridComp: grid);
            var moved = 0;
            foreach (var other in _onBelt)
            {
                if (other == conveyorUid || _conveyed.Contains(other))
                    continue;
                if (moved >= ConveyorMaxMoved)
                    break;

                var otherXform = Transform(other);
                if (!ConveysOnTiles(other, otherXform) || _gravity.IsWeightless(other) ||
                    _map.LocalToTile(gridUid, grid, otherXform.Coordinates) != tile)
                {
                    continue;
                }

                _conveyed.Add(other);
                moved++;
                if (ConveyorAct(other, conveyorUid))
                    continue;
                EnsureComp<VgGlideComponent>(other);
                Step(other, dir, ConveyorDelay);
            }
        }
    }

    /// <summary>vg13 conveyor_act(): offers <paramref name="item"/> to each anchored thing the belt points into.</summary>
    private bool ConveyorAct(EntityUid item, EntityUid conveyor)
    {
        foreach (var target in _beltTarget)
        {
            if (target == item || !Transform(target).Anchored)
                continue;
            var ev = new VgConveyorActEvent(item, conveyor);
            RaiseLocalEvent(target, ref ev);
            if (ev.Handled)
                return true;
        }
        return false;
    }
}

/// <summary>
///     vg13 conveyor_act(): raised on a machine a running conveyor points into, offering it what's on the belt. Set
///     <see cref="Handled"/> if it took it (the belt then doesn't step it).
/// </summary>
[ByRefEvent]
public record struct VgConveyorActEvent(EntityUid Item, EntityUid Conveyor)
{
    public bool Handled;
}
