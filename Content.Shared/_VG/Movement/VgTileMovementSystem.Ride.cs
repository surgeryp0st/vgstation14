using Content.Shared.Conveyor;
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

    private TimeSpan _nextConveyor;
    private readonly HashSet<EntityUid> _conveyed = new();
    private readonly HashSet<EntityUid> _onBelt = new();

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
            foreach (var other in _onBelt)
            {
                if (other == conveyorUid || _conveyed.Contains(other))
                    continue;

                var otherXform = Transform(other);
                if (!ConveysOnTiles(other, otherXform) || _gravity.IsWeightless(other) ||
                    _map.LocalToTile(gridUid, grid, otherXform.Coordinates) != tile)
                {
                    continue;
                }

                _conveyed.Add(other);
                EnsureComp<VgGlideComponent>(other);
                Step(other, dir, ConveyorDelay);
            }
        }
    }
}
