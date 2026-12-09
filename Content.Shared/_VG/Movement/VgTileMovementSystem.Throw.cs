using System.Numerics;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 throw_at() (code/game/atoms_movable.dm): a thrown thing goes a tile at a time, in cardinal steps along
///     vg13's line to the turf clicked, <see cref="VgThrownComponent.Speed"/> tiles a decisecond, up to its range. A
///     step that's blocked is a bump (to_bump(): throw_impact() on what blocked it) and the throw ends where it is;
///     an item isn't dense, so it flies onto a mob's tile and hits everyone standing there (hit_check(), PreImpact()),
///     landing on that tile; lying mobs it flies over. Hitting a wall it bounces back a tile; something loose it hits
///     is shoved a tile on. Short of anything it lands level with the turf clicked or at the end of its range, unless
///     there's no gravity, where it flies on until it hits something. Hits and landings go through SS14's thrown item
///     events. Called from a <c>// VG</c> hook in <c>ThrowingSystem.TryThrow</c>; flight is server-side.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    /// <summary>
    ///     vg13 throw_speed and throw_range defaults (atoms_movable.dm).
    /// </summary>
    public const int DefaultThrowSpeed = 2;
    public const int DefaultThrowRange = 7;

    private static readonly TimeSpan Decisecond = TimeSpan.FromSeconds(0.1);

    /// <summary>vg13 throw_impact() on a dense turf: spawn(2) step(src, turn(dir, 180)).</summary>
    private static readonly TimeSpan BounceDelay = TimeSpan.FromSeconds(0.2);

    private readonly Dictionary<string, VgThrowPrototype?> _throwStats = new();
    private readonly List<EntityUid> _hitList = new();
    private readonly HashSet<EntityUid> _hitSet = new();

    /// <summary>A throw from the hand about to start: vg13 throw_item()'s target, range and speed.</summary>
    private (EntityUid Item, EntityUid Thrower, MapCoordinates Target)? _handThrow;

    /// <summary>
    ///     vg13's throwforce, throw_speed and throw_range of a thing: its own <c>vgThrow</c> row or the nearest
    ///     parent's; null for vg13's defaults (1, 2 and 7).
    /// </summary>
    public VgThrowPrototype? ThrowStats(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } entityProto)
            return null;

        if (_throwStats.TryGetValue(entityProto.ID, out var cached))
            return cached;

        VgThrowPrototype? found = null;
        foreach (var parent in _proto.EnumerateParents<Robust.Shared.Prototypes.EntityPrototype>(entityProto.ID, includeSelf: true))
        {
            if (_proto.TryIndex(parent.ID, out found))
                break;

            // A dormant SS14 item (SS14<id>, under the vg13 item that took its place) keeps the row of its old id.
            const string dormant = Content.Shared._VG.Clothing.VgClothingSystem.DormantPrefix;
            if (parent.ID.StartsWith(dormant) && _proto.TryIndex(parent.ID[dormant.Length..], out found))
                break;
        }

        _throwStats[entityProto.ID] = found;
        return found;
    }

    /// <summary>
    ///     The VG hook in HandsSystem.ThrowHeldItem: the next throw of <paramref name="item"/> is vg13's throw_item()
    ///     at the turf clicked, not SS14's throw clamped to the hands' range.
    /// </summary>
    public void HandThrow(EntityUid thrower, EntityUid item, MapCoordinates target)
    {
        // vg13 throw_item(): throw_mode_off().
        _combat.SetThrowMode(thrower, false);
        _handThrow = (item, thrower, target);
    }

    /// <summary>
    ///     vg13 throw_item()'s throw_mult: the species' (1 for all that are in) plus half for each level of
    ///     get_strength() over 1 (hulk, the strong gene, a sportiness of 5 or more from what's in the blood).
    /// </summary>
    public float ThrowMult(EntityUid thrower)
    {
        var mult = 1f;
        var sport = new VgGetSportinessEvent(1f);
        RaiseLocalEvent(thrower, ref sport);
        if (sport.Sportiness >= 5f)
            mult += 0.5f;
        if (Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, thrower, Content.Shared._VG.Genetics.VgMutations.Hulk))
            mult += 0.5f;
        if (Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, thrower, Content.Shared._VG.Genetics.VgMutations.Strong))
            mult += 0.5f;
        return mult;
    }

    private (EntityUid Item, float Range, float Speed)? _throwAt;

    /// <summary>
    ///     vg13 throw_at(get_edge_target_turf(loc, dir), range, speed): sent off the way <paramref name="dir"/> points,
    ///     that many tiles at that speed. Server only.
    /// </summary>
    public bool ThrowAt(EntityUid uid, Vector2 dir, float range, float speed, EntityUid? thrower = null)
    {
        if (_net.IsClient || dir.LengthSquared() < 0.0001f || range < 1 || TerminatingOrDeleted(uid))
            return false;

        var step = new Vector2(Math.Sign(dir.X), Math.Sign(dir.Y));
        _throwAt = (uid, range, speed);
        var thrown = EntityManager.System<ThrowingSystem>().TryThrow(uid, step * range, user: thrower, pushbackRatio: 0, recoil: false,
            playSound: false);
        _throwAt = null;
        return thrown;
    }

    /// <summary>
    ///     vg13 throw_at(target, range, speed): sent at the turf <paramref name="target"/> is on, at most that many
    ///     tiles, at that speed. Server only.
    /// </summary>
    public bool ThrowAtTarget(EntityUid uid, MapCoordinates target, float range, float speed, EntityUid? thrower = null)
    {
        if (_net.IsClient || range < 1 || TerminatingOrDeleted(uid))
            return false;
        var from = _transform.GetMapCoordinates(uid);
        var delta = target.Position - from.Position;
        if (from.MapId != target.MapId || delta.LengthSquared() < 0.0001f)
            return false;

        _throwAt = (uid, range, speed);
        var thrown = EntityManager.System<ThrowingSystem>().TryThrow(uid, delta, user: thrower, pushbackRatio: 0, recoil: false,
            playSound: false);
        _throwAt = null;
        return thrown;
    }

    /// <summary>
    ///     The VG hook in TryThrow: takes the throw over. Returns whether it did (SS14 then gives no impulse).
    /// </summary>
    public bool TryStartTileThrow(EntityUid uid, Vector2 direction, EntityUid? thrower, ThrownItemComponent thrown, float speed)
    {
        if (!_tileThrows || !_enabled)
        {
            StartPhysicsThrow(uid, thrower, speed);
            return false;
        }

        if (direction.LengthSquared() < 0.0001f)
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
        // vg13 throw_at(): with no speed given, the thing's own throw_speed.
        var stats = ThrowStats(uid);
        float range = DefaultThrowRange;
        var flySpeed = stats?.Speed ?? DefaultThrowSpeed;

        // vg13 throw_item(): at the turf clicked, as far and as fast as the thing goes, times the thrower's strength.
        // vg13 throw_at(target, range, speed) from code.
        if (_throwAt is { } at && at.Item == uid)
        {
            range = at.Range;
            flySpeed = at.Speed;
        }

        if (_handThrow is { } hand)
        {
            _handThrow = null;
            if (hand.Item == uid)
            {
                var mult = ThrowMult(hand.Thrower);
                range = (stats?.Range ?? DefaultThrowRange) * mult;
                flySpeed = (stats?.Speed ?? DefaultThrowSpeed) * mult;
                if (hand.Target.MapId == xform.MapID)
                    targetTile = FrameTile(frame, hand.Target.Position);

                var message = Content.Shared._VG.Chat.VgChatFormat.Wrap("vg-throw-thrown",
                    ("user", Content.Shared.IdentityManagement.Identity.Entity(hand.Thrower, EntityManager)), ("item", uid));
                _vgPopup.Visible(hand.Thrower, message, message, null, PopupType.SmallCaution);
            }
        }

        var comp = EnsureComp<VgThrownComponent>(uid);
        comp.Thrower = thrower;
        // vg13: usr a hulk makes it a really strong throw (throwing = 2), which goes on through the mobs it hits.
        comp.Strong = thrower != null &&
                      Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, thrower.Value, Content.Shared._VG.Genetics.VgMutations.Hulk);
        comp.Drift = false;
        comp.FrameOrigin = frame.Origin;
        comp.FrameRotation = frame.Rotation;
        comp.Tile = startTile;
        comp.Target = targetTile;
        comp.Speed = flySpeed;
        comp.VgSpeed = flySpeed;
        comp.ImpactSpeed = speed;
        comp.Range = range;
        comp.Travelled = 0;
        comp.NextStep = _timing.CurTime;

        // vg13 measures the line once, from where it starts.
        comp.DistX = Math.Abs(targetTile.X - startTile.X);
        comp.DistY = Math.Abs(targetTile.Y - startTile.Y);
        comp.Dx = targetTile.X > startTile.X ? 1 : -1;
        comp.Dy = targetTile.Y > startTile.Y ? 1 : -1;
        comp.XMajor = comp.DistX > comp.DistY;
        comp.Error = comp.XMajor ? comp.DistX / 2f - comp.DistY : comp.DistY / 2f - comp.DistX;
        return true;
    }

    /// <summary>
    ///     A throw SS14's physics flies (<c>vg.tile_throws</c> off): marked as a vg13 throw so that what it hits gets vg13's
    ///     hitby() (<see cref="PhysicsHit"/>), with vg13's throw speed (the thing's throw_speed times the thrower's
    ///     throw_mult) for the damage, and the "X has thrown Y." of a throw from the hand. Server only.
    /// </summary>
    private void StartPhysicsThrow(EntityUid uid, EntityUid? thrower, float speed)
    {
        var hand = _handThrow;
        _handThrow = null;
        if (_net.IsClient)
            return;

        var stats = ThrowStats(uid);
        var vgSpeed = stats?.Speed ?? DefaultThrowSpeed;
        if (_throwAt is { } at && at.Item == uid)
            vgSpeed = at.Speed;

        if (hand is { } h && h.Item == uid)
        {
            vgSpeed *= ThrowMult(h.Thrower);
            var message = Content.Shared._VG.Chat.VgChatFormat.Wrap("vg-throw-thrown",
                ("user", Content.Shared.IdentityManagement.Identity.Entity(h.Thrower, EntityManager)), ("item", uid));
            _vgPopup.Visible(h.Thrower, message, message, null, PopupType.SmallCaution);
        }

        var comp = EnsureComp<VgThrownComponent>(uid);
        comp.Physics = true;
        comp.Drift = false;
        comp.Thrower = thrower;
        comp.Strong = thrower != null &&
                      Content.Shared._VG.Genetics.VgMutations.Has(EntityManager, thrower.Value, Content.Shared._VG.Genetics.VgMutations.Hulk);
        comp.Speed = vgSpeed;
        comp.VgSpeed = vgSpeed;
        comp.ImpactSpeed = speed;
        comp.Hit.Clear();
    }

    /// <summary>
    ///     The VG hook in ThrownItemSystem's collision: a physics-flown vg13 throw touching something is vg13's
    ///     throw_impact() on it (hitby(), caught, the thing's own impact, SS14's thrown-hit events); physics does the
    ///     bouncing. A lying mob is flown over and a shield may stop it, as in <see cref="HitCheck"/>; an ordinary throw
    ///     drops at the first mob it hits, a hulk's goes on. Returns whether it took the collision over.
    /// </summary>
    public bool PhysicsHit(EntityUid uid, ThrownItemComponent thrown, EntityUid other)
    {
        if (!TryComp<VgThrownComponent>(uid, out var comp) || !comp.Physics)
            return false;

        // Only the server decides what a throw hit.
        if (_net.IsClient || TerminatingOrDeleted(other) || !comp.Hit.Add(other))
            return true;

        var mob = HasComp<Content.Shared.Mobs.Components.MobStateComponent>(other);
        if (mob && _standing.IsDown(other))
            return true;

        if (mob && !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(uid) &&
            EntityManager.System<Content.Shared._VG.Combat.VgShieldSystem>().CheckShields(other, (ThrowStats(uid)?.Force ?? 1f) * (comp.VgSpeed / 5f), uid))
        {
            StopPhysicsThrow(uid, thrown);
            return true;
        }

        var body = CompOrNull<PhysicsComponent>(uid);
        var dir = body != null && body.LinearVelocity.LengthSquared() > 0.0001f ? body.LinearVelocity.GetDir() : Direction.Invalid;
        var hitEv = new VgThrowImpactEvent(uid, other, comp.Thrower, comp.VgSpeed, dir);
        RaiseLocalEvent(other, ref hitEv);
        if (hitEv.Caught || TerminatingOrDeleted(uid))
            return true;

        var impacted = new Content.Shared._VG.Objects.VgThrownImpactedEvent(other, hitEv.Speed);
        RaiseLocalEvent(uid, ref impacted);
        if (TerminatingOrDeleted(uid))
            return true;

        EntityManager.System<ThrownItemSystem>().ThrowCollideInteraction(thrown, uid, other);

        // vg13 hit_check(): an ordinary throw ends at the mob it hits and comes down there.
        if (mob && !comp.Strong && !TerminatingOrDeleted(uid) && HasComp<ThrownItemComponent>(uid))
            StopPhysicsThrow(uid, thrown);
        return true;
    }

    /// <summary>A physics throw comes down where it is: no more velocity, SS14's landing, the end of the throw.</summary>
    private void StopPhysicsThrow(EntityUid uid, ThrownItemComponent thrown)
    {
        RemComp<VgThrownComponent>(uid);
        var thrownSystem = EntityManager.System<ThrownItemSystem>();
        if (TryComp<PhysicsComponent>(uid, out var physics))
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
            _physics.SetAngularVelocity(uid, 0f, body: physics);
            thrownSystem.LandComponent(uid, thrown, physics, thrown.PlayLandSound);
        }

        if (!TerminatingOrDeleted(uid) && HasComp<ThrownItemComponent>(uid))
            thrownSystem.StopThrow(uid, thrown);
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
            comp.Range = float.MaxValue;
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
        UpdateBounces(now);
        var query = EntityQueryEnumerator<VgThrownComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            // Nowhere to step: off every map (deleted with its map, in nullspace), or a map or grid itself.
            if (!xform.ParentUid.IsValid() || xform.MapUid == null)
            {
                RemCompDeferred<VgThrownComponent>(uid);
                continue;
            }

            // A physics throw is SS14's to fly: it's done when SS14's throw is.
            if (comp.Physics)
            {
                if (!HasComp<ThrownItemComponent>(uid))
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

        Vector2i step;
        if (comp.Drift)
        {
            // A drift (vg13 process_inertia(): step(src, inertia_dir)) may go diagonally.
            step = comp.XMajor ? new Vector2i(comp.Dx, 0) : new Vector2i(0, comp.Dy);
            comp.Error -= comp.XMajor ? comp.DistY : comp.DistX;
            if (comp.Error < 0)
            {
                step += comp.XMajor ? new Vector2i(0, comp.Dy) : new Vector2i(comp.Dx, 0);
                comp.Error += comp.XMajor ? comp.DistX : comp.DistY;
            }
        }
        else if (comp.XMajor)
        {
            // vg13's modified Bresenham: one cardinal step at a time, the short axis whenever the error runs out.
            if (comp.Error < 0)
            {
                step = new Vector2i(0, comp.Dy);
                comp.Error += comp.DistX;
            }
            else
            {
                step = new Vector2i(comp.Dx, 0);
                comp.Error -= comp.DistY;
            }
        }
        else if (comp.Error < 0)
        {
            step = new Vector2i(comp.Dx, 0);
            comp.Error += comp.DistY;
        }
        else
        {
            step = new Vector2i(0, comp.Dy);
            comp.Error -= comp.DistX;
        }

        var frame = (comp.FrameOrigin, comp.FrameRotation);
        var fromWorld = FromFrame(frame, new Vector2(comp.Tile.X + 0.5f, comp.Tile.Y + 0.5f));
        var next = comp.Tile + step;
        var target = FromFrame(frame, new Vector2(next.X + 0.5f, next.Y + 0.5f));

        // vg13 Move(): what's dense in the way stops it there (to_bump()). An item isn't dense itself, so mobs don't
        // stop it: it flies onto their tile.
        var dense = !HasComp<Content.Shared.Item.ItemComponent>(ent);
        EntityUid? hit;
        if (step.X != 0 && step.Y != 0)
        {
            // A drift's diagonal step gets through if either way round its corner is clear.
            var viaX = FromFrame(frame, new Vector2(comp.Tile.X + step.X + 0.5f, comp.Tile.Y + 0.5f));
            var viaY = FromFrame(frame, new Vector2(comp.Tile.X + 0.5f, comp.Tile.Y + step.Y + 0.5f));
            hit = ThrowBlocker(ent, xform, fromWorld, viaX, comp.Thrower, dense) ?? ThrowBlocker(ent, xform, viaX, target, comp.Thrower, dense);
            if (hit != null && (ThrowBlocker(ent, xform, fromWorld, viaY, comp.Thrower, dense) ?? ThrowBlocker(ent, xform, viaY, target, comp.Thrower, dense)) == null)
                hit = null;
        }
        else
        {
            hit = ThrowBlocker(ent, xform, fromWorld, target, comp.Thrower, dense);
        }

        // vg13 disposal Cross(): a thrown item coming into a disposal unit's tile lands in it or bounces off the rim,
        // and stops either way. SS14's throw-insert containers (server-side) take it from the hit.
        if (hit == null && ent.Comp2 != null)
            hit = ThrowCatcher(ent, xform, target, comp.Thrower);

        if (hit != null)
        {
            if (ent.Comp2 != null)
                ThrowImpact((ent, comp, ent.Comp2), hit.Value, step, bumped: true);
            if (HasComp<VgThrownComponent>(ent))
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

        // vg13 hit_check(): everyone standing on the tile it came onto is hit, and an ordinary throw ends there.
        if (ent.Comp2 != null && HitCheck((ent, comp, ent.Comp2), xform, step))
        {
            if (HasComp<VgThrownComponent>(ent))
                EndThrow(ent);
            return false;
        }

        return true;
    }

    /// <summary>
    ///     vg13 hit_check(): throw_impact() on each thing on the thrown thing's tile that PreImpact() says it hits (a
    ///     mob that isn't lying down). Returns whether the throw ends (a hulk's goes on).
    /// </summary>
    private bool HitCheck(Entity<VgThrownComponent, ThrownItemComponent> ent, TransformComponent xform, Vector2i step)
    {
        _hitSet.Clear();
        _hitList.Clear();
        var here = _transform.GetWorldPosition(xform);
        if (xform.GridUid is { } gridUid && xform.ParentUid == gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var tile = _map.LocalToTile(gridUid, grid, xform.Coordinates);
            _lookup.GetLocalEntitiesIntersecting(gridUid, tile, _hitSet, gridComp: grid);
            foreach (var other in _hitSet)
            {
                var otherXform = Transform(other);
                if (otherXform.ParentUid == gridUid && _map.LocalToTile(gridUid, grid, otherXform.Coordinates) == tile)
                    _hitList.Add(other);
            }
        }
        else
        {
            _lookup.GetEntitiesInRange(xform.MapID, here, 0.45f, _hitSet);
            _hitList.AddRange(_hitSet);
        }

        var stopped = false;
        foreach (var other in _hitList)
        {
            if (other == ent.Owner || TerminatingOrDeleted(other) || TerminatingOrDeleted(ent))
                continue;

            // vg13 /mob/living/PreImpact(): lying down, it flies over.
            if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(other) || _standing.IsDown(other))
                continue;

            // vg13 /mob/living/carbon/PreImpact(): a shield may stop an object (not a mob) before it hits, and the
            // throw is over (on_block(): throwing = FALSE).
            if (!HasComp<Content.Shared.Mobs.Components.MobStateComponent>(ent) &&
                EntityManager.System<Content.Shared._VG.Combat.VgShieldSystem>().CheckShields(other, (ThrowStats(ent)?.Force ?? 1f) * (ent.Comp1.VgSpeed / 5f), ent))
            {
                stopped = true;
                continue;
            }

            ThrowImpact(ent, other, step, bumped: false);
            // Caught: it's in a hand, and hits nobody else.
            if (!HasComp<VgThrownComponent>(ent))
                return true;
            if (!ent.Comp1.Strong)
                stopped = true;
        }

        return stopped || TerminatingOrDeleted(ent) || !HasComp<ThrownItemComponent>(ent);
    }

    /// <summary>
    ///     vg13 throw_impact(hit_atom): a mob or an object is hitby() it (SS14's thrown-hit events carry that), a loose
    ///     object is shoved a step the way it was going, and off a wall it bounces back a tile two deciseconds on.
    /// </summary>
    private void ThrowImpact(Entity<VgThrownComponent, ThrownItemComponent> ent, EntityUid hit, Vector2i step, bool bumped)
    {
        var comp = ent.Comp1;
        var dir = new Vector2(step.X, step.Y).GetDir();

        // vg13 to_bump() passes no speed, so hitby() falls back to its own 5.
        var hitEv = new VgThrowImpactEvent(ent, hit, comp.Thrower, bumped ? 5f : comp.VgSpeed, dir);
        RaiseLocalEvent(hit, ref hitEv);

        // vg13 throw_impact(): hitby() returned true, "grabbed the item". Nothing else of the impact happens.
        if (hitEv.Caught)
            return;

        // vg13 /obj/throw_impact(): what the thing thrown makes of it (breakables break).
        var impacted = new Content.Shared._VG.Objects.VgThrownImpactedEvent(hit, hitEv.Speed);
        RaiseLocalEvent(ent, ref impacted);
        if (TerminatingOrDeleted(ent))
            return;

        EntityManager.System<ThrownItemSystem>().ThrowCollideInteraction(ent.Comp2, ent, hit);
        // Eggs splat, bottles smash: SS14's high-speed impact, at the speed it was thrown.
        if (!TerminatingOrDeleted(ent) && TryComp<Content.Shared.Damage.Components.DamageOnHighSpeedImpactComponent>(ent, out var impact))
            EntityManager.System<Content.Shared.Damage.Systems.DamageOnHighSpeedImpactSystem>().VgImpact((ent.Owner, impact), comp.ImpactSpeed);

        if (TerminatingOrDeleted(hit) || HasComp<Content.Shared.Mobs.Components.MobStateComponent>(hit))
            return;

        var hitXform = Transform(hit);
        if (IsWall(hit))
        {
            // vg13: a dense turf. Mechs don't bounce off walls; nothing else is exempt.
            if (!TerminatingOrDeleted(ent))
            {
                var bounce = EnsureComp<VgThrowBounceComponent>(ent);
                bounce.At = _timing.CurTime + BounceDelay;
                bounce.Dir = dir.GetOpposite();
            }

            return;
        }

        // vg13: if(!O.anchored) step(O, src.dir), at once.
        if (!hitXform.Anchored && !(TryComp<PhysicsComponent>(hit, out var hitBody) && hitBody.BodyType == Robust.Shared.Physics.BodyType.Static) &&
            hitXform.ParentUid == hitXform.GridUid)
        {
            EnsureComp<VgGlideComponent>(hit);
            StepCardinal(hit, dir, TimeSpan.Zero);
        }
    }

    /// <summary>
    ///     Ends a vg13 throw in the air with no landing (vg13 hitby() catching it: throwing = 0 before put_in_hands()),
    ///     so that nothing splats or shatters in the hand that takes it.
    /// </summary>
    public void CatchThrown(EntityUid uid)
    {
        RemComp<VgThrownComponent>(uid);
        RemComp<VgThrowBounceComponent>(uid);
        if (TryComp<ThrownItemComponent>(uid, out var thrown))
            EntityManager.System<ThrownItemSystem>().StopThrow(uid, thrown);
    }

    /// <summary>A vg13 wall turf: SS14's walls carry a Wall component (server-side).</summary>
    private bool IsWall(EntityUid uid)
    {
        return EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall) && HasComp(uid, wall.Type);
    }

    /// <summary>
    ///     vg13 throw_impact() on a dense turf: two deciseconds on, the thing steps back the way it came, if it's
    ///     still lying on a turf.
    /// </summary>
    private void UpdateBounces(TimeSpan now)
    {
        var query = EntityQueryEnumerator<VgThrowBounceComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var bounce, out var xform))
        {
            if (now < bounce.At)
                continue;

            RemCompDeferred<VgThrowBounceComponent>(uid);
            if (xform.Anchored || xform.GridUid is not { } grid || xform.ParentUid != grid || HasComp<VgThrownComponent>(uid))
                continue;

            EnsureComp<VgGlideComponent>(uid);
            StepCardinal(uid, bounce.Dir, Decisecond);
        }
    }

    /// <summary>
    ///     vg13 Move() for the thrown thing: the first solid thing in the way of the step, if any. Mobs standing there
    ///     only stop something dense (another mob, a crate), as vg13's /mob/Cross().
    /// </summary>
    private EntityUid? ThrowBlocker(EntityUid uid, TransformComponent xform, Vector2 from, Vector2 to, EntityUid? thrower, bool dense)
    {
        if (xform.MapUid is { } mapUid && _map.TryFindGridAt(mapUid, to, out var gridUid, out var grid) &&
            _map.TryGetTileRef(gridUid, grid, _map.WorldToTile(gridUid, grid, to), out var tileRef) && !tileRef.Tile.IsEmpty)
        {
            var gridTo = tileRef.GridIndices;
            var gridFrom = _map.WorldToTile(gridUid, grid, from);
            return Blocker(uid, (gridUid, grid), gridFrom, gridTo, thrower, moverDense: dense);
        }

        return SpaceBlocker(uid, xform.MapID, from, to, thrower, dense);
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
        // vg13 throw_at(): at the end of its flight an object has a throw_impact() with the turf it comes down on.
        if (_net.IsServer && !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(ent))
        {
            var impacted = new Content.Shared._VG.Objects.VgThrownImpactedEvent(null, ent.Comp1.VgSpeed);
            RaiseLocalEvent(ent, ref impacted);
            if (TerminatingOrDeleted(ent))
                return;
        }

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
    ///     Flown by SS14's physics (<c>vg.tile_throws</c> off) rather than tile by tile: only vg13's hits apply.
    /// </summary>
    [ViewVariables] public bool Physics;

    /// <summary>What a physics throw has hit already, each only once.</summary>
    [ViewVariables] public HashSet<EntityUid> Hit = new();

    /// <summary>
    ///     The speed SS14 would have thrown it at, for its high-speed impact damage when it hits something.
    /// </summary>
    [ViewVariables] public float ImpactSpeed;

    /// <summary>
    ///     vg13 throw_at()'s speed (the thing's throw_speed times the thrower's throw_mult), which hitby() scales
    ///     throwforce by.
    /// </summary>
    [ViewVariables] public float VgSpeed = 2;

    /// <summary>
    ///     vg13 throwing = 2: a really strong throw (a hulk's), which doesn't stop at the mobs it hits.
    /// </summary>
    [ViewVariables] public bool Strong;
    [ViewVariables] public float Range;
    [ViewVariables] public int Travelled;
    [ViewVariables] public TimeSpan NextStep;
}

/// <summary>
///     vg13 throw_impact() on a wall: the thrown thing steps back a tile shortly after. Server-only.
/// </summary>
[RegisterComponent]
public sealed partial class VgThrowBounceComponent : Component
{
    [ViewVariables] public TimeSpan At;
    [ViewVariables] public Direction Dir;
}

/// <summary>
///     vg13 hitby(AM, speed, dir): raised on what a vg13 throw hit, before SS14's thrown-hit events. Server-only.
/// </summary>
/// <param name="Speed">throw_at()'s speed for something flown into, hitby()'s default 5 for a bump.</param>
[ByRefEvent]
public record struct VgThrowImpactEvent(EntityUid Thrown, EntityUid Target, EntityUid? Thrower, float Speed, Direction Dir)
{
    /// <summary>vg13 hitby() returning true: the mob caught it, and the throw is over.</summary>
    public bool Caught;
}

/// <summary>
///     vg13 reagents.get_sportiness(): the product of the sport values of the reagents in a mob's blood. Raised on the
///     mob; the server's metabolism answers.
/// </summary>
[ByRefEvent]
public record struct VgGetSportinessEvent(float Sportiness);

/// <summary>
///     vg13's throw numbers of an item (throwforce, throw_speed, throw_range), named after its entity prototype.
///     Generated by Tools/_VG/items/gen_throw.py.
/// </summary>
[Robust.Shared.Prototypes.Prototype("vgThrow")]
public sealed partial class VgThrowPrototype : Robust.Shared.Prototypes.IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public float Force = 1;
    [DataField] public float Speed = 2;
    [DataField] public float Range = 7;

    /// <summary>vg13 sharpness: 0 blunt, 1 cutting well, 1.5 really sharp.</summary>
    [DataField] public float Sharpness;

    /// <summary>vg13 sharpness_flags &amp; SHARP_TIP: a point, which pins who it sticks in to a wall.</summary>
    [DataField] public bool SharpTip;

    /// <summary>vg13 damtype of an /obj/item/weapon (the vg damage type); brute when not given.</summary>
    [DataField] public string? Damtype;
}
