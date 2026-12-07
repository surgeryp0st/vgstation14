using System.Numerics;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 throw_at() (code/game/atoms_movable.dm): a thrown thing goes tile by tile along a line to the tile clicked,
///     <see cref="VgThrownComponent.Speed"/> tiles a decisecond, up to its range. It hits the first standing mob or
///     solid thing in its way and stops there; lying mobs it flies over (vg13 hit_check()/PreImpact()). Short of
///     anything, it lands on the clicked tile or at the end of its range, unless there's no gravity, where it flies on
///     until it hits something. Hits and landings go through SS14's thrown item events, so damage and the rest work as
///     before. Called from a <c>// VG</c> hook in <c>ThrowingSystem.TryThrow</c>; flight is server-side, gliding on clients.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    /// <summary>
    ///     vg13 throw_speed and throw_range defaults (atoms_movable.dm).
    /// </summary>
    public const int DefaultThrowSpeed = 2;
    public const int DefaultThrowRange = 7;

    private static readonly TimeSpan Decisecond = TimeSpan.FromSeconds(0.1);

    /// <summary>
    ///     The VG hook in TryThrow: takes the throw over. Returns whether it did (SS14 then gives no impulse).
    /// </summary>
    public bool TryStartTileThrow(EntityUid uid, Vector2 direction, EntityUid? thrower, ThrownItemComponent thrown, float speed)
    {
        if (!_enabled || !_tileThrows || direction.LengthSquared() < 0.0001f)
            return false;

        var xform = Transform(uid);
        if (xform.MapUid == null || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
            return false;

        // SS14 would land it on a timer: vg13's flight ends when it ends.
        thrown.LandTime = thrown.ThrownTime + TimeSpan.FromHours(1);
        Dirty(uid, thrown);

        // The server flies it; clients see it glide.
        if (_net.IsClient)
            return true;

        EnsureComp<VgGlideComponent>(uid);
        // vg13: nothing spins in flight (BYOND has no rotation), and an item is drawn the one way it always is,
        // however it was turned in the thrower's hand. Mobs and furniture keep their facing.
        if (TryComp<PhysicsComponent>(uid, out var spinning))
            _physics.SetAngularVelocity(uid, 0f, body: spinning);
        if (HasComp<Content.Shared.Item.ItemComponent>(uid))
            _transform.SetLocalRotation(uid, Angle.Zero, xform);
        var frame = ThrowFrame(uid, thrower);
        var start = _transform.GetWorldPosition(xform);
        var startTile = FrameTile(frame, start);
        var targetTile = FrameTile(frame, start + direction);

        var comp = EnsureComp<VgThrownComponent>(uid);
        comp.Thrower = thrower;
        comp.FrameOrigin = frame.Origin;
        comp.FrameRotation = frame.Rotation;
        comp.Tile = startTile;
        comp.Target = targetTile;
        comp.Speed = DefaultThrowSpeed;
        comp.ImpactSpeed = speed;
        comp.Range = DefaultThrowRange;
        comp.Travelled = 0;
        comp.NextStep = _timing.CurTime;

        // vg13 measures the line once, from where it starts.
        comp.DistX = Math.Abs(targetTile.X - startTile.X);
        comp.DistY = Math.Abs(targetTile.Y - startTile.Y);
        comp.Dx = targetTile.X > startTile.X ? 1 : -1;
        comp.Dy = targetTile.Y > startTile.Y ? 1 : -1;
        comp.XMajor = comp.DistX > comp.DistY;
        comp.Error = comp.XMajor ? comp.DistX / 2f : comp.DistY / 2f;
        return true;
    }

    /// <summary>
    ///     The tiles a throw follows: the grid it's on, or open space's (the thrower's frame; else the world's).
    /// </summary>
    private (Vector2 Origin, Angle Rotation) ThrowFrame(EntityUid uid, EntityUid? thrower)
    {
        var xform = Transform(uid);
        if (xform.GridUid is { } grid && xform.ParentUid == grid)
        {
            var (pos, rot) = _transform.GetWorldPositionRotation(grid);
            return (pos, rot);
        }

        return thrower != null ? SpaceFrame(thrower.Value) : (Vector2.Zero, Angle.Zero);
    }

    private Vector2i FrameTile((Vector2 Origin, Angle Rotation) frame, Vector2 world)
    {
        var local = ToFrame(frame, world);
        return new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
    }

    /// <summary>
    ///     No gravity where it is: open space, a space tile (lattice), or a grid without gravity.
    /// </summary>
    private bool ZeroGravityAt(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return !(TryComp<Content.Shared.Gravity.GravityComponent>(xform.MapUid, out var mapGravity) && mapGravity.Enabled);

        if (!(TryComp<Content.Shared.Gravity.GravityComponent>(gridUid, out var gravity) && gravity.Enabled))
            return true;

        return IsSpaceTile((gridUid, grid), _map.LocalToTile(gridUid, grid, xform.Coordinates));
    }

    /// <summary>
    ///     vg13 process_inertia() for objects: something loose moving with no gravity (knocked into space, at the end of
    ///     a throw that hit nothing solid) drifts on a tile every half second instead of sliding. Checked every half
    ///     second; mobs drift through their own tile movement.
    /// </summary>
    private void DriftObjects()
    {
        if (!_tileThrows)
            return;

        var now = _timing.CurTime;
        if (now < _nextObjectDrift)
            return;
        _nextObjectDrift = now + DriftDelay;

        // Only bodies the physics engine has awake can be moving: copied, as the loop changes things.
        _awake.Clear();
        _awake.AddRange(_physics.AwakeBodies);
        foreach (var (uid, body, xform) in _awake)
        {
            if (TerminatingOrDeleted(uid) || !body.Awake || body.BodyType == Robust.Shared.Physics.BodyType.Static || body.LinearVelocity.LengthSquared() < 0.01f ||
                xform.Anchored || xform.MapUid == null || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid ||
                HasComp<VgTileMoverComponent>(uid) || HasComp<VgThrownComponent>(uid) || HasComp<ThrownItemComponent>(uid) ||
                HasComp<Content.Shared.Projectiles.ProjectileComponent>(uid) || !ZeroGravityAt(uid) ||
                // A grid (a shuttle under way) is not a loose object: stepping it would land it on the station.
                HasComp<Robust.Shared.Map.Components.MapGridComponent>(uid))
            {
                continue;
            }

            var velocity = body.LinearVelocity;
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);
            StartObjectDrift(uid, xform, velocity, now);
        }
    }

    /// <summary>
    ///     Sets something loose drifting a tile every half second the way it was going (world space), as vg13's
    ///     process_inertia() does for anything that moved onto a tile without gravity.
    /// </summary>
    private void StartObjectDrift(EntityUid uid, TransformComponent xform, Vector2 direction, TimeSpan now)
    {
        {
            EnsureComp<VgGlideComponent>(uid);

            var frame = ThrowFrame(uid, null);
            var start = _transform.GetWorldPosition(xform);
            var startTile = FrameTile(frame, start);
            // Somewhere far off the way it was going.
            var targetTile = FrameTile(frame, start + Vector2.Normalize(direction) * 1000);

            var comp = EnsureComp<VgThrownComponent>(uid);
            comp.Drift = true;
            comp.FrameOrigin = frame.Origin;
            comp.FrameRotation = frame.Rotation;
            comp.Tile = startTile;
            comp.Target = targetTile;
            comp.Speed = 0.2f;
            comp.Range = int.MaxValue;
            comp.Travelled = 0;
            comp.NextStep = now + DriftDelay;
            comp.DistX = Math.Abs(targetTile.X - startTile.X);
            comp.DistY = Math.Abs(targetTile.Y - startTile.Y);
            comp.Dx = targetTile.X > startTile.X ? 1 : -1;
            comp.Dy = targetTile.Y > startTile.Y ? 1 : -1;
            comp.XMajor = comp.DistX > comp.DistY;
            comp.Error = comp.XMajor ? comp.DistX / 2f : comp.DistY / 2f;
        }
    }

    /// <summary>
    ///     vg13 Move()'s set_inertia(last_move) and turf Entered()'s inertial_drift(): a loose object stepped (pushed,
    ///     slid, let go of) onto a tile without gravity drifts on the way it went, unless whoever pulls it holds it.
    /// </summary>
    private void ObjectStepped(EntityUid uid, Direction dir)
    {
        if (_net.IsClient || !_tileThrows || HasComp<VgThrownComponent>(uid) || HasComp<ThrownItemComponent>(uid))
            return;

        var xform = Transform(uid);
        if (xform.Anchored || !ZeroGravityAt(uid) ||
            TryComp<Content.Shared.Movement.Pulling.Components.PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
        {
            return;
        }

        var frame = ThrowFrame(uid, null);
        StartObjectDrift(uid, xform, frame.Rotation.RotateVec(dir.ToVec()), _timing.CurTime);
    }

    private TimeSpan _nextObjectDrift;
    private readonly List<Entity<PhysicsComponent, TransformComponent>> _awake = new();

    private void UpdateThrows()
    {
        if (_net.IsClient || !_enabled)
            return;

        DriftObjects();

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgThrownComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            // Nowhere to step: off every map (deleted with its map, in nullspace), or a map or grid itself.
            if (!xform.ParentUid.IsValid() || xform.MapUid == null)
            {
                RemCompDeferred<VgThrownComponent>(uid);
                continue;
            }

            // Picked up, caught, or otherwise stopped by SS14 (or a drift that's been picked up or anchored).
            ThrownItemComponent? thrown = null;
            if (comp.Drift
                    ? xform.Anchored || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid
                    : !TryComp(uid, out thrown))
            {
                RemCompDeferred<VgThrownComponent>(uid);
                continue;
            }

            var stepTime = Decisecond / Math.Max(0.01f, comp.Speed);
            while (comp.NextStep <= now && !TerminatingOrDeleted(uid) && HasComp<VgThrownComponent>(uid))
            {
                comp.NextStep += stepTime;
                if (!ThrowStep((uid, comp, thrown), xform, stepTime))
                    break;
            }
        }
    }

    /// <summary>
    ///     One step of vg13 throw_at()'s line. Returns false once the throw is over.
    /// </summary>
    private bool ThrowStep(Entity<VgThrownComponent, ThrownItemComponent?> ent, TransformComponent xform, TimeSpan glide)
    {
        var comp = ent.Comp1;

        // A drift goes on while there's no gravity and nothing to stop it.
        if (comp.Drift && !ZeroGravityAt(ent))
        {
            RemCompDeferred<VgThrownComponent>(ent);
            return false;
        }

        // vg13: on until it's level with the target along the long axis (or its range runs out).
        var reachedTarget = comp.XMajor
            ? comp.Dx > 0 ? comp.Tile.X >= comp.Target.X : comp.Tile.X <= comp.Target.X
            : comp.Dy > 0 ? comp.Tile.Y >= comp.Target.Y : comp.Tile.Y <= comp.Target.Y;
        if ((reachedTarget || comp.Travelled >= comp.Range) && !ZeroGravityAt(ent))
        {
            EndThrow(ent);
            return false;
        }

        // vg13's line (Bresenham), but taking the minor axis together with the major one as a diagonal step rather
        // than as a step of its own: vg13 zigzags, which gliding shows as a staircase.
        var step = comp.XMajor ? new Vector2i(comp.Dx, 0) : new Vector2i(0, comp.Dy);
        comp.Error -= comp.XMajor ? comp.DistY : comp.DistX;
        if (comp.Error < 0)
        {
            step += comp.XMajor ? new Vector2i(0, comp.Dy) : new Vector2i(comp.Dx, 0);
            comp.Error += comp.XMajor ? comp.DistX : comp.DistY;
        }

        var frame = (comp.FrameOrigin, comp.FrameRotation);
        var fromWorld = FromFrame(frame, new Vector2(comp.Tile.X + 0.5f, comp.Tile.Y + 0.5f));
        var next = comp.Tile + step;
        var target = FromFrame(frame, new Vector2(next.X + 0.5f, next.Y + 0.5f));

        // What's in the way is hit, and the throw stops there. A diagonal step gets through if either way round its
        // corner is clear (as vg13's two steps would).
        EntityUid? hit;
        if (step.X != 0 && step.Y != 0)
        {
            var viaX = FromFrame(frame, new Vector2(comp.Tile.X + step.X + 0.5f, comp.Tile.Y + 0.5f));
            var viaY = FromFrame(frame, new Vector2(comp.Tile.X + 0.5f, comp.Tile.Y + step.Y + 0.5f));
            hit = ThrowBlocker(ent, xform, fromWorld, viaX, comp.Thrower) ?? ThrowBlocker(ent, xform, viaX, target, comp.Thrower);
            if (hit != null && (ThrowBlocker(ent, xform, fromWorld, viaY, comp.Thrower) ?? ThrowBlocker(ent, xform, viaY, target, comp.Thrower)) == null)
                hit = null;
        }
        else
        {
            hit = ThrowBlocker(ent, xform, fromWorld, target, comp.Thrower);
        }

        // vg13 disposal Cross(): a thrown item coming into a disposal unit's tile lands in it or bounces off the rim,
        // and stops either way. SS14's throw-insert containers (server-side) take it from the hit.
        if (hit == null && ent.Comp2 != null)
            hit = ThrowCatcher(ent, xform, target, comp.Thrower);

        if (hit != null)
        {
            if (ent.Comp2 != null)
            {
                EntityManager.System<ThrownItemSystem>().ThrowCollideInteraction(ent.Comp2, ent, hit.Value);
                // Eggs splat, bottles smash: SS14's high-speed impact, at the speed it was thrown.
                if (TryComp<Content.Shared.Damage.Components.DamageOnHighSpeedImpactComponent>(ent, out var impact))
                    EntityManager.System<Content.Shared.Damage.Systems.DamageOnHighSpeedImpactSystem>().VgImpact((ent, impact), comp.ImpactSpeed);
            }
            EndThrow(ent);
            return false;
        }

        if (xform.MapUid is { } mapUid && _map.TryFindGridAt(mapUid, target, out var gridUid, out var grid) &&
            _map.TryGetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, target), out var tileRef) && !tileRef.Tile.IsEmpty)
        {
            LandOnGrid(ent, xform, (gridUid, grid), tileRef.GridIndices, glide);
        }
        else
        {
            MoveToWorld(ent, xform, target, glide);
        }

        comp.Tile = next;
        comp.Travelled++;
        return true;
    }

    /// <summary>
    ///     vg13 PreImpact(): the first standing mob or solid thing on the tile ahead (lying mobs and the thrower aren't).
    /// </summary>
    private EntityUid? ThrowBlocker(EntityUid uid, TransformComponent xform, Vector2 from, Vector2 to, EntityUid? thrower)
    {
        if (xform.MapUid is { } mapUid && _map.TryFindGridAt(mapUid, to, out var gridUid, out var grid) &&
            _map.TryGetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, to), out var tileRef) && !tileRef.Tile.IsEmpty)
        {
            var gridTo = tileRef.GridIndices;
            var gridFrom = _map.WorldToTile(gridUid, grid, from);
            return Blocker(uid, (gridUid, grid), gridFrom, gridTo, thrower);
        }

        return SpaceBlocker(uid, xform.MapID, from, to, thrower);
    }

    /// <summary>
    ///     Something on the tile ahead that catches thrown items (a disposal unit), if it's an item flying into it.
    /// </summary>
    private EntityUid? ThrowCatcher(EntityUid uid, TransformComponent xform, Vector2 to, EntityUid? thrower)
    {
        if (!HasComp<Content.Shared.Item.ItemComponent>(uid) || xform.MapUid is not { } mapUid ||
            !_map.TryFindGridAt(mapUid, to, out var gridUid, out var grid) ||
            !EntityManager.ComponentFactory.TryGetRegistration("ThrowInsertContainer", out var catcher))
        {
            return null;
        }

        _candidates.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, _map.WorldToTile(gridUid, grid, to), _candidates, gridComp: grid);
        foreach (var other in _candidates)
        {
            if (other != uid && other != thrower && HasComp(other, catcher.Type))
                return other;
        }

        return null;
    }

    /// <summary>
    ///     vg13: it comes to rest. SS14's landing (sounds, slips, breaking) and the end of the throw.
    /// </summary>
    private void EndThrow(Entity<VgThrownComponent, ThrownItemComponent?> ent)
    {
        RemCompDeferred<VgThrownComponent>(ent);
        if (ent.Comp2 == null)
            return;

        var thrownSystem = EntityManager.System<ThrownItemSystem>();
        if (TryComp<PhysicsComponent>(ent, out var physics))
        {
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: physics);
            thrownSystem.LandComponent(ent, ent.Comp2, physics, ent.Comp2.PlayLandSound);
        }

        if (!TerminatingOrDeleted(ent) && HasComp<ThrownItemComponent>(ent))
            thrownSystem.StopThrow(ent, ent.Comp2);
    }
}

/// <summary>
///     A vg13 throw in flight (<see cref="VgTileMovementSystem"/>): the line it's following, in the tiles it started on.
///     Server-only.
/// </summary>
[RegisterComponent]
public sealed partial class VgThrownComponent : Component
{
    [ViewVariables] public EntityUid? Thrower;
    [ViewVariables] public Vector2 FrameOrigin;
    [ViewVariables] public Angle FrameRotation;
    [ViewVariables] public Vector2i Tile;
    [ViewVariables] public Vector2i Target;
    [ViewVariables] public bool XMajor;
    [ViewVariables] public int DistX;
    [ViewVariables] public int DistY;
    [ViewVariables] public int Dx;
    [ViewVariables] public int Dy;
    [ViewVariables] public float Error;
    /// <summary>
    ///     Tiles a decisecond (vg13 fly_speed); a zero-g drift is 0.2, a tile every half second.
    /// </summary>
    [ViewVariables] public float Speed;

    /// <summary>
    ///     A drift rather than a throw: no thrown-item state, nothing hit for damage, and it only stops at something.
    /// </summary>
    [ViewVariables] public bool Drift;

    /// <summary>
    ///     The speed SS14 would have thrown it at, for its high-speed impact damage when it hits something.
    /// </summary>
    [ViewVariables] public float ImpactSpeed;
    [ViewVariables] public int Range;
    [ViewVariables] public int Travelled;
    [ViewVariables] public TimeSpan NextStep;
}
