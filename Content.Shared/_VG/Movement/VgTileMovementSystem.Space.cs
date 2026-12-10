using System.Numerics;
using Content.Shared._VG.Random;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 space movement (code/game/atoms_movable.dm Process_Spacemove() and process_inertia(),
///     code/modules/mob/mob_movement.dm). Space tiles have no gravity, lattice and catwalks included. Without gravity a
///     step needs something to push off: a tile with gravity, lattice or a catwalk, or something dense and anchored,
///     all within a tile; or a working jetpack. Pushing off has a 5% chance to slip you on the way you last moved.
///     Every step sets the way you drift: on a tile without gravity you drift on a tile every 0.5 s until there's
///     something to stop yourself on. Off the grid, the drift carries on as a velocity at the same speed.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    [Dependency] private VgJetpackSystem _jetpack = default!;

    /// <summary>
    ///     vg13 INERTIA_MOVEDELAY: a drift step every 5 deciseconds.
    /// </summary>
    public static readonly TimeSpan DriftDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>
    ///     vg13 Process_Spaceslipping(5).
    /// </summary>
    private const float SpaceSlipChance = 0.05f;

    private const int SaltSpaceSlip = 0x7112;

    private static readonly Robust.Shared.Prototypes.EntProtoId Catwalk = "Catwalk";

    private readonly HashSet<EntityUid> _pushOff = new();
    private List<Entity<MapGridComponent>> _nearGrids = new();

    /// <summary>
    ///     VG hook in <see cref="SharedGravitySystem"/>: a vg mob on a space tile (no tile, lattice) is weightless, as
    ///     vg13's space turfs have no gravity. Only after nothing else (magboots) has decided.
    /// </summary>
    public bool OnSpaceTile(EntityUid uid, TransformComponent? xform = null)
    {
        if (!_enabled || !HasComp<VgTileMoverComponent>(uid) || !Resolve(uid, ref xform, false) ||
            xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return false;
        }

        return IsSpaceTile((gridUid, grid), _map.LocalToTile(gridUid, grid, xform.Coordinates));
    }

    /// <summary>
    ///     vg13's /turf/space: a square of a z-level grid with nothing on it (<c>VgSpace</c>).
    /// </summary>
    public bool IsOpenSpace(Tile tile)
    {
        return !tile.IsEmpty && _tileDefs[tile.TypeId].ID == "VgSpace";
    }

    private bool IsSpaceTile(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return true;

        return _tileDefs[tileRef.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: true };
    }

    /// <summary>
    ///     vg13 Process_Spacemove(): whether there's anything to push off (or a jetpack to fly with).
    ///     <paramref name="checkDrift"/> is vg13's check_drift: whether this is to stop a drift, which a jetpack only
    ///     does with stabilisation on (<see cref="VgJetpackSystem"/>).
    /// </summary>
    public bool CanPushOff(EntityUid uid, bool checkDrift = false)
    {
        if (Restrained(uid))
            return false;

        if (_jetpack.Thrusts(uid, checkDrift))
            return true;

        var xform = Transform(uid);
        if (xform.GridUid is { } gridUid && xform.ParentUid == gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
            var gridHasGravity = TryComp<GravityComponent>(gridUid, out var gravity) && gravity.Enabled;

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var tile = here + new Vector2i(x, y);
                    if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                        continue;

                    // A tile with gravity next to you (not your own: vg13's orange()), or lattice anywhere in reach.
                    // Plain space (VgSpace) is nothing to push off.
                    if (IsOpenSpace(tileRef.Tile))
                        continue;
                    var space = _tileDefs[tileRef.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: true };
                    if (!space && gridHasGravity && (x != 0 || y != 0) || space)
                        return true;
                }
            }
        }
        else if (xform.MapUid is { } mapUid)
        {
            // In open space: any grid tile within a tile of you (a station's edge, lattice).
            var world = _transform.GetWorldPosition(xform);
            var box = new Box2(world - new Vector2(1.45f), world + new Vector2(1.45f));
            _nearGrids.Clear();
            _map.FindGridsIntersecting(mapUid, box, ref _nearGrids, includeMap: false);
            foreach (var near in _nearGrids)
            {
                // Only tiles really next to you: the box is the world's, and a turned grid's tiles in it can be further.
                var local = Vector2.Transform(world, _transform.GetInvWorldMatrix(near.Owner));
                foreach (var tileRef in _map.GetTilesIntersecting(near.Owner, near.Comp, box))
                {
                    if (tileRef.Tile.IsEmpty || IsOpenSpace(tileRef.Tile))
                        continue;

                    var min = (Vector2) tileRef.GridIndices * near.Comp.TileSize;
                    var closest = Vector2.Clamp(local, min, min + new Vector2(near.Comp.TileSize));
                    if ((closest - local).Length() <= 1f)
                        return true;
                }
            }
        }

        // Catwalks, and anything dense and anchored, within a tile.
        _pushOff.Clear();
        _lookup.GetEntitiesInRange(uid, 1.5f, _pushOff, LookupFlags.Static | LookupFlags.Sundries);
        foreach (var other in _pushOff)
        {
            if (other == uid)
                continue;

            if (MetaData(other).EntityPrototype?.ID == Catwalk.Id)
                return true;

            if (Transform(other).Anchored && TryComp<PhysicsComponent>(other, out var body) && body.Hard && body.CanCollide)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 client/Move() without gravity: a step only if there's something to push off, and pushing off may slip.
    ///     Returns the direction to step, or null to stay put.
    /// </summary>
    private Direction? SpaceStep(EntityUid uid, VgTileMoverComponent tile, Direction wanted)
    {
        if (!CanPushOff(uid))
            return null;

        // Slipping: 5%, not on a catwalk, not for the unconscious.
        if (tile.LastMove != Direction.Invalid && !_mobState.IsIncapacitated(uid) && !OnCatwalk(uid))
        {
            var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(uid).Id, 0, SaltSpaceSlip);
            if (random.NextDouble() < SpaceSlipChance)
            {
                _vgPopup.Self(uid, Loc.GetString("vg-space-slipped"), uid);
                return tile.LastMove;
            }
        }

        return wanted;
    }

    private bool OnCatwalk(EntityUid uid)
    {
        _pushOff.Clear();
        _lookup.GetEntitiesInRange(uid, 0.4f, _pushOff, LookupFlags.Static | LookupFlags.Sundries);
        foreach (var other in _pushOff)
        {
            if (MetaData(other).EntityPrototype?.ID == Catwalk.Id)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 Move()'s set_inertia() and Entered()'s inertial_drift(): after a step, the way it went is the way it
    ///     drifts, if the new tile has no gravity and there's nothing to stop on. Stepping off the grid drifts on as a
    ///     velocity.
    /// </summary>
    private void AfterStep(EntityUid uid, Direction dir)
    {
        if (!TryComp<VgTileMoverComponent>(uid, out var tile))
        {
            ObjectStepped(uid, dir);
            return;
        }

        // Landed on a grid at another angle: the step's direction in that grid's tiles.
        if (tile.LandedTurn != Angle.Zero)
        {
            dir = tile.LandedTurn.RotateVec(dir.ToVec()).GetDir();
            tile.LandedTurn = Angle.Zero;
        }

        tile.LastMove = dir;
        if (TryComp<Content.Shared.Gravity.GravityAffectedComponent>(uid, out var gravity)) // not everything that drifts feels gravity
            _gravity.RefreshWeightless((uid, gravity));

        var stepped = new VgSteppedEvent(dir);
        RaiseLocalEvent(uid, ref stepped);

        // vg13 gun mode: someone held up moving (and riders of something that moved, which counts as running).
        var aim = EntityManager.System<Content.Shared._VG.Combat.VgAimSystem>();
        aim.TargetActed(uid, tile.Running ? Content.Shared._VG.Combat.VgHeldUpAction.Ran : Content.Shared._VG.Combat.VgHeldUpAction.Walked);
        aim.RidersMoved(uid);

        var drifting = _gravity.IsWeightless(uid) && !CanPushOff(uid, checkDrift: true);
        tile.DriftDir = drifting ? dir : Direction.Invalid;
        tile.NextDrift = _timing.CurTime + DriftDelay;
        Dirty(uid, tile);
    }

    /// <summary>
    ///     The tile frame of open space for this mover: the tiles of the grid it last stood on, carried on out into space
    ///     (its origin and rotation in the world). Never on a grid: the world's own squares.
    /// </summary>
    public (Vector2 Origin, Angle Rotation) SpaceFrame(EntityUid uid)
    {
        if (TryComp<VgTileMoverComponent>(uid, out var tile) && tile.SpaceGrid is { } grid && !TerminatingOrDeleted(grid) &&
            Transform(grid).MapUid == Transform(uid).MapUid)
        {
            var (pos, rot) = _transform.GetWorldPositionRotation(grid);
            return (pos, rot);
        }

        return (Vector2.Zero, Angle.Zero);
    }

    private Vector2 ToFrame((Vector2 Origin, Angle Rotation) frame, Vector2 world)
    {
        return (-frame.Rotation).RotateVec(world - frame.Origin);
    }

    private Vector2 FromFrame((Vector2 Origin, Angle Rotation) frame, Vector2 local)
    {
        return frame.Origin + frame.Rotation.RotateVec(local);
    }

    /// <summary>
    ///     The centre of the space tile a world position is on.
    /// </summary>
    private Vector2 SpaceTileCentre((Vector2 Origin, Angle Rotation) frame, Vector2 world)
    {
        var local = ToFrame(frame, world);
        return FromFrame(frame, new Vector2(MathF.Floor(local.X) + 0.5f, MathF.Floor(local.Y) + 0.5f));
    }

    /// <summary>
    ///     A step in open space, off any grid. vg13's space is tiles like the rest of the map: here, the tiles of the
    ///     grid it came from, carried on (<see cref="SpaceFrame"/>). The step goes to the next one's centre, unless
    ///     something solid is there; one that reaches a grid lands on its tile's centre, and the grid takes over.
    ///     Directions are in that frame.
    /// </summary>
    private bool StepInSpace(EntityUid uid, TransformComponent xform, Direction dir, TimeSpan glide, EntityUid? ignore)
    {
        var frame = SpaceFrame(uid);
        if (HasComp<VgTileMoverComponent>(uid) && MovesHere(uid))
            _transform.SetWorldRotation(uid, frame.Rotation.RotateVec(dir.ToVec()).ToWorldAngle());

        var old = _transform.GetWorldPosition(xform);
        var oldLocal = ToFrame(frame, old);
        var from = new Vector2i((int) MathF.Floor(oldLocal.X), (int) MathF.Floor(oldLocal.Y));
        var to = from + dir.ToIntVec();
        var target = FromFrame(frame, new Vector2(to.X + 0.5f, to.Y + 0.5f));
        var mapId = xform.MapID;

        // Onto a grid: its tile's centre, blocked as on the grid.
        if (_map.TryFindGridAt(xform.MapUid!.Value, target, out var gridUid, out var grid) &&
            _map.TryGetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, target), out var landing) && !landing.Tile.IsEmpty)
        {
            var gridTo = landing.GridIndices;
            var gridFrom = _map.WorldToTile(gridUid, grid, FromFrame(frame, new Vector2(from.X + 0.5f, from.Y + 0.5f)));
            if (Blocker(uid, (gridUid, grid), gridFrom, gridTo, ignore) is { } gridBlocker)
            {
                Bump(uid, gridBlocker, dir);
                return false;
            }

            // Exactly on its tile, in its own coordinates.
            LandOnGrid(uid, xform, (gridUid, grid), gridTo, glide);
            PullAfterInSpace(uid, old, glide);
            return true;
        }
        else if (SpaceBlocker(uid, mapId, old, target, ignore) is { } blocker)
        {
            Bump(uid, blocker, dir);
            return false;
        }

        MoveToWorld(uid, xform, target, glide);
        PullAfterInSpace(uid, old, glide);
        return true;
    }

    /// <summary>
    ///     Something solid on the open-space square ahead (a floating mob standing up, anything hard).
    /// </summary>
    private EntityUid? SpaceBlocker(EntityUid mover, MapId mapId, Vector2 from, Vector2 to, EntityUid? ignore, bool moverDense = true)
    {
        if (!TryComp<PhysicsComponent>(mover, out var moverBody) || !TryComp<FixturesComponent>(mover, out var moverFixtures))
            return null;

        _candidates.Clear();
        _lookup.GetEntitiesInRange(mapId, to, 0.45f, _candidates);
        var edge = (from + to) / 2;
        foreach (var other in _candidates)
        {
            if (other == mover || other == ignore)
                continue;

            if (moverDense && DenseMover(other) && !_standing.IsDown(other))
                return other;

            if (Blocks((mover, moverBody, moverFixtures), other, from, to, edge) != null)
                return other;
        }

        return null;
    }

    /// <summary>
    ///     MoveTo() by world position: puts it there at once, gliding from where it's drawn.
    /// </summary>
    private void MoveToWorld(EntityUid uid, TransformComponent xform, Vector2 target, TimeSpan glide)
    {
        if (!MovesHere(uid))
            return;

        var drawn = DrawnWorld(uid, xform);
        _transform.SetWorldPosition((uid, xform), target);
        if (TryComp<PhysicsComponent>(uid, out var body))
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.WakeBody(uid, body: body);
        }

        GlideFromWorld(uid, xform, drawn, glide);
    }

    /// <summary>
    ///     MoveToWorld() onto a grid tile's centre, set in the grid's own coordinates so it's exact.
    /// </summary>
    private void LandOnGrid(EntityUid uid, TransformComponent xform, Entity<MapGridComponent> grid, Vector2i tile, TimeSpan glide)
    {
        if (!MovesHere(uid))
            return;

        var drawn = DrawnWorld(uid, xform);
        var local = _map.TileCenterToVector(grid, tile);
        _transform.SetCoordinates(uid, xform, new EntityCoordinates(grid, local));
        if (TryComp<PhysicsComponent>(uid, out var body))
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            _physics.WakeBody(uid, body: body);
        }

        GlideFromWorld(uid, xform, drawn, glide);

        // This grid's tiles are the frame now: a drift (and the last move) turned into its directions, so landing on a
        // grid at another angle keeps going the same way across the world.
        if (TryComp<VgTileMoverComponent>(uid, out var mover))
        {
            mover.LandedTurn = SpaceFrame(uid).Rotation - _transform.GetWorldRotation(grid);
            mover.SpaceGrid = grid;
            Dirty(uid, mover);
        }
    }

    /// <summary>
    ///     PullAfter() in open space: what you pull comes into the square you left once it's no longer next to you.
    /// </summary>
    private void PullAfterInSpace(EntityUid uid, Vector2 left, TimeSpan glide)
    {
        if (!TryComp<PullerComponent>(uid, out var puller) || puller.Pulling is not { } pulled)
            return;

        var pulledXform = Transform(pulled);
        var here = _transform.GetWorldPosition(uid);
        var at = _transform.GetWorldPosition(pulledXform);
        var offset = at - here;
        if (MathF.Abs(offset.X) < 1.5f && MathF.Abs(offset.Y) < 1.5f && (MathF.Abs(offset.X) < 0.5f || MathF.Abs(offset.Y) < 0.5f))
            return;

        if ((at - left).Length() > 1.5f || pulledXform.Anchored)
        {
            if (!_timing.ApplyingState && TryComp<PullableComponent>(pulled, out var pullable))
                _pulling.TryStopPull(pulled, pullable, uid);
            return;
        }

        MoveToWorld(pulled, pulledXform, SpaceTileCentre(SpaceFrame(uid), left), glide);
    }

    /// <summary>
    ///     A weightless vg mover given a velocity by SS14 physics (gun recoil, throwing, being thrown off the grid, airflow)
    ///     is pushed a tile that way instead and drifts on (vg13 apply_inertia()).
    /// </summary>
    private void SpaceVelocityToDrift(EntityUid uid, VgTileMoverComponent tile, TransformComponent xform)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || body.LinearVelocity.LengthSquared() < 0.01f ||
            HasComp<Content.Shared.Throwing.ThrownItemComponent>(uid) ||
            xform.GridUid != null && !_gravity.IsWeightless(uid))
        {
            return;
        }

        var velocity = body.LinearVelocity;
        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

        // Back on a whole square first; the push goes the velocity's way in the tiles' own directions.
        Direction dir;
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            dir = (-_transform.GetWorldRotation(gridUid)).RotateVec(velocity).GetDir();
            MoveTo(uid, (gridUid, grid), _map.LocalToTile(gridUid, grid, xform.Coordinates), DriftDelay);
        }
        else
        {
            var frame = SpaceFrame(uid);
            dir = (-frame.Rotation).RotateVec(velocity).GetDir();
            MoveToWorld(uid, xform, SpaceTileCentre(frame, _transform.GetWorldPosition(xform)), DriftDelay);
        }

        // vg13 apply_inertia(): a step that way, then the drift carries on (or stops if there's something to hold).
        if (!Step(uid, dir, DriftDelay))
        {
            tile.LastMove = dir;
            tile.DriftDir = Direction.Invalid;
            Dirty(uid, tile);
        }
    }

    /// <summary>
    ///     vg13 mobs are always on a turf. Anything SS14 physics pushed off a tile's centre on a grid (a shove with
    ///     gravity, an impulse that wasn't a tile throw) is stopped and put back on the tile it's on once nothing is
    ///     flying it.
    /// </summary>
    private void KeepOnTile(EntityUid uid, TransformComponent xform)
    {
        if (xform.GridUid is not { } gridUid || xform.Anchored || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            HasComp<Content.Shared.Throwing.ThrownItemComponent>(uid) || HasComp<VgThrownComponent>(uid) ||
            TryComp<Content.Shared.Buckle.Components.BuckleComponent>(uid, out var buckle) && buckle.Buckled) // a strap's own offset
        {
            return;
        }

        // Only a real push (a tile a second or more): physics also nudges a mob out of what it stands in (a surgeon at
        // an operating table), and snapping back against that every tick would break whatever it's doing.
        if (!TryComp<PhysicsComponent>(uid, out var body) || body.LinearVelocity.LengthSquared() < 1f)
            return;

        var tileIndices = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var centre = _map.TileCenterToVector((gridUid, grid), tileIndices);
        var off = (xform.LocalPosition - centre).LengthSquared() > 0.0025f;
        _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
        if (off)
            MoveTo(uid, (gridUid, grid), FreeTileNear(uid, (gridUid, grid), xform.LocalPosition, tileIndices), DriftDelay);
    }

    /// <summary>
    ///     The tile to settle something pushed off its tile centre on: the one it's over, unless that's a wall or
    ///     something else solid and anchored it was squeezed into (a physics throw against a wall leaves a mob's centre
    ///     just over the wall's edge), then the nearest open one next to it.
    /// </summary>
    private Vector2i FreeTileNear(EntityUid uid, Entity<MapGridComponent> grid, Vector2 local, Vector2i tile)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !SolidAnchoredOn(grid, tile, body.CollisionMask))
            return tile;

        var best = tile;
        var bestDistance = float.MaxValue;
        foreach (var dir in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            var next = tile.Offset(dir);
            if (!_map.TryGetTileRef(grid, grid.Comp, next, out var tileRef) || tileRef.Tile.IsEmpty ||
                SolidAnchoredOn(grid, next, body.CollisionMask))
            {
                continue;
            }

            var distance = (_map.TileCenterToVector(grid, next) - local).LengthSquared();
            if (distance < bestDistance)
            {
                best = next;
                bestDistance = distance;
            }
        }

        return best;
    }

    private bool SolidAnchoredOn(Entity<MapGridComponent> grid, Vector2i tile, int mask)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var other))
        {
            // Walls and the like that fill the tile, not a table or bed you can lie on.
            if (TryComp<PhysicsComponent>(other, out var body) && body.CanCollide && body.Hard && (body.CollisionLayer & mask) != 0 &&
                (body.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.Impassable) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     vg13 process_inertia(): drift steps. Server-side; the client sees them glide in.
    /// </summary>
    private void UpdateDrift()
    {
        if (_net.IsClient || !_enabled)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgTileMoverComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var tile, out var xform))
        {
            if (Handles(uid, xform))
            {
                SpaceVelocityToDrift(uid, tile, xform);
                KeepOnTile(uid, xform);
            }

            if (tile.DriftDir == Direction.Invalid || now < tile.NextDrift)
                continue;

            var dir = tile.DriftDir;
            tile.DriftDir = Direction.Invalid;
            Dirty(uid, tile);

            // vg13 can_apply_inertia(): not anchored, not held by someone pulling it.
            if (!Handles(uid, xform) || xform.Anchored || !_gravity.IsWeightless(uid) || CanPushOff(uid, checkDrift: true) ||
                TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            {
                continue;
            }

            Step(uid, dir, DriftDelay);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateDrift();
        UpdateConveyors();
        UpdateThrows();
    }
}
