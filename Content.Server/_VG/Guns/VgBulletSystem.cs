using System.Linq;
using System.Numerics;
using Content.Server.Projectiles;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Guns;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Guns;

/// <summary>
///     vg13 projectile flight (code/modules/projectiles/projectile.dm process_step(), bresenham_step(), to_bump()).
///     A shot from a vg gun doesn't fly by SS14 physics: it steps from tile to tile along vg13's staircase, a step every
///     1/speed seconds, the cross-axis step taken in the same moment as the next (so diagonals aren't slower). Each step
///     it bumps into the first solid thing in its way to the next tile (what SS14 physics says blocks bullets: walls,
///     windows, standing mobs, machines), or moves in. Grilles let two shots in three through; a mob lying down, or
///     anything else that is only hit when aimed at, is hit only if it is what was clicked, when the shot enters its tile;
///     the shooter is never hit unless the shot was reflected. A narrow miss or a shot that goes through flies on. The
///     sprite is drawn on the straight line from the shooter to the clicked tile (update_pixel()); it jumps a tile at a
///     time, as in BYOND. The hit is SS14's projectile hit with vg13's own impact: the impact sprite for three
///     deciseconds on the side the shot came from, and pierce.ogg on a mob, metal_impact.ogg on anything else.
/// </summary>
public sealed class VgBulletSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ProjectileSystem _projectiles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgArmorSystem _armor = default!;

    /// <summary>vg13 grille Cross(): a projectile's grillepasschance.</summary>
    private const float GrillePassChance = 0.66f;

    /// <summary>No shot flies further than this many steps (vg13 bullets fly until they hit something).</summary>
    private const int MaxSteps = 200;

    /// <summary>Things this close to the middle of the shot's own tile were passed already.</summary>
    private const float OwnTile = 0.25f;

    private static readonly SoundSpecifier MobImpact = new SoundPathSpecifier("/Audio/_VG/weapons/pierce.ogg");
    private static readonly SoundSpecifier SolidImpact = new SoundPathSpecifier("/Audio/_VG/Items/metal_impact.ogg");

    /// <summary>vg13 playsound(..., 30, 1): 30% volume, varied.</summary>
    private static readonly AudioParams ImpactParams = AudioParams.Default.WithVolume(-10.5f).WithVariation(0.125f);

    private readonly List<EntityUid> _flying = new();
    private readonly List<(EntityUid Uid, float Distance)> _candidates = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGunComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<VgBulletComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnAmmoShot(Entity<VgGunComponent> gun, ref AmmoShotEvent args)
    {
        var target = CompOrNull<GunComponent>(gun)?.Target;
        foreach (var shot in args.FiredProjectiles)
        {
            Launch(shot, target);
        }
    }

    /// <summary>SS14 physics never touches a vg13 shot: it meets things by its tiles.</summary>
    private void OnPreventCollide(Entity<VgBulletComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>
    ///     vg13 OnFired(): the shot takes over from SS14 physics where it was fired, toward where it was going.
    /// </summary>
    public void Launch(EntityUid shot, EntityUid? original)
    {
        if (TerminatingOrDeleted(shot) || !HasComp<ProjectileComponent>(shot) ||
            !TryComp<PhysicsComponent>(shot, out var physics) || !TryComp<FixturesComponent>(shot, out var fixtures))
        {
            return;
        }

        var velocity = _physics.GetMapLinearVelocity(shot, physics);
        var speed = velocity.Length();
        if (speed < 0.01f)
            return;

        var bullet = EnsureComp<VgBulletComponent>(shot);
        bullet.Original = original;
        bullet.Interval = TimeSpan.FromSeconds(1 / speed);
        bullet.NextStep = _timing.CurTime;
        bullet.FiredBy = CompOrNull<ProjectileComponent>(shot)?.Shooter;
        bullet.Mask = 0;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            bullet.Mask |= fixture.CollisionMask;
        }

        Aim(shot, bullet, _transform.GetMapCoordinates(shot), velocity);
        _physics.SetLinearVelocity(shot, Vector2.Zero, body: physics);
        _physics.SetAngularVelocity(shot, 0, body: physics);
        Place(shot, bullet);
    }

    /// <summary>The shot's tiles start where it is, toward a direction (also after a reflection).</summary>
    private void Aim(EntityUid shot, VgBulletComponent bullet, MapCoordinates from, Vector2 worldDirection)
    {
        bullet.Map = from.MapId;
        if (_maps.TryFindGridAt(from, out var gridUid, out var grid))
        {
            bullet.Frame = gridUid;
            bullet.Tile = _maps.TileIndicesFor(gridUid, grid, from);
            worldDirection = (-_transform.GetWorldRotation(gridUid)).RotateVec(worldDirection);
        }
        else
        {
            bullet.Frame = null;
            bullet.Tile = new Vector2i((int) MathF.Floor(from.Position.X), (int) MathF.Floor(from.Position.Y));
        }

        bullet.Steps = VgBresenham.Toward(worldDirection);
        bullet.Origin = Centre(bullet.Tile);
        bullet.Direction = Vector2.Normalize(worldDirection);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _flying.Clear();
        var query = EntityQueryEnumerator<VgBulletComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _flying.Add(uid);
        }

        var now = _timing.CurTime;
        foreach (var uid in _flying)
        {
            if (!TryComp<VgBulletComponent>(uid, out var bullet) || !TryComp<ProjectileComponent>(uid, out var projectile))
                continue;

            while (bullet.NextStep <= now && Flying(uid, projectile))
            {
                bullet.NextStep += bullet.Interval;

                // bresenham_step() returns 0 for a cross-axis step: the next step follows at once.
                bool along;
                do
                {
                    if (!Step(uid, bullet, projectile, out along))
                        break;
                } while (!along && Flying(uid, projectile));
            }
        }
    }

    private bool Flying(EntityUid uid, ProjectileComponent projectile)
    {
        return !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) && !projectile.ProjectileSpent;
    }

    /// <summary>One bresenham_step(): bump into what is in the way to the next tile, or move in. False once it's done.</summary>
    private bool Step(EntityUid uid, VgBulletComponent bullet, ProjectileComponent projectile, out bool along)
    {
        if (++bullet.Taken > MaxSteps)
        {
            along = true;
            QueueDel(uid);
            return false;
        }

        var next = bullet.Tile;
        along = bullet.Steps.Step(ref next);

        var from = World(bullet, Centre(bullet.Tile));
        var to = World(bullet, Centre(next));
        var direction = to - from;
        var length = direction.Length();
        if (length > 0.0001f)
        {
            // What is fixed in place stops the shot where it stands in the way (walls, windows on a tile's edge); what
            // can move (mobs, crates) stops it by the tile it is on, wherever on the tile.
            _candidates.Clear();
            var ray = new CollisionRay(from, direction / length, bullet.Mask);
            foreach (var hit in _physics.IntersectRay(bullet.Map, ray, length, uid, returnOnFirstHit: false))
            {
                if (hit.Distance >= OwnTile && Transform(hit.HitEntity).Anchored)
                    _candidates.Add((hit.HitEntity, hit.Distance));
            }

            foreach (var other in _lookup.GetEntitiesIntersecting(bullet.Map, Box2.CenteredAround(to, new Vector2(1.4f, 1.4f)), LookupFlags.Dynamic | LookupFlags.Sundries))
            {
                if (other == uid || Transform(other).Anchored || TileOf(bullet, other) != next || !Solid(other, bullet.Mask))
                    continue;

                _candidates.Add((other, Vector2.Distance(from, _transform.GetWorldPosition(other))));
            }

            foreach (var (other, _) in _candidates.OrderBy(c => c.Distance))
            {
                if (bullet.Passed.Contains(other) || !Bumps(bullet, projectile, other))
                    continue;

                // vg13 grille Cross(): most shots go through the bars.
                if (MetaData(other).EntityPrototype?.ID.Contains("Grille") == true && _random.Prob(GrillePassChance))
                {
                    bullet.Passed.Add(other);
                    continue;
                }

                return Hit(uid, bullet, projectile, other, next, next - bullet.Tile);
            }
        }

        bullet.Tile = next;
        Place(uid, bullet);

        // vg13 bump_original_check(): what was clicked is hit on its tile, standing or not.
        if (bullet.Original is { } original && !bullet.Passed.Contains(original) && !TerminatingOrDeleted(original) &&
            original != bullet.FiredBy && TileOf(bullet, original) == next)
        {
            return Hit(uid, bullet, projectile, original, next, Vector2i.Zero);
        }

        return true;
    }

    /// <summary>Whether it has a hard fixture a shot collides with.</summary>
    private bool Solid(EntityUid uid, int mask)
    {
        if (!TryComp<PhysicsComponent>(uid, out var physics) || !physics.CanCollide || !TryComp<FixturesComponent>(uid, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & mask) != 0)
                return true;
        }

        return false;
    }

    /// <summary>Whether a solid thing in the way stops the shot (vg13 Cross() of what's on the next tile).</summary>
    private bool Bumps(VgBulletComponent bullet, ProjectileComponent projectile, EntityUid other)
    {
        // vg13 to_bump(): the firer isn't hit by their own shot unless it was sent back.
        if (other == bullet.FiredBy && !bullet.Reflected)
            return false;

        // Lying mobs, crates and the like are only hit when aimed at (vg13: they aren't dense; the clicked one is hit).
        if (TryComp<RequireProjectileTargetComponent>(other, out var require) && require.Active && other != bullet.Original)
            return false;

        return true;
    }

    /// <summary>vg13 to_bump() and bullet_act(): the hit, and then the impact, a flight on, or the end of the shot.</summary>
    private bool Hit(EntityUid uid, VgBulletComponent bullet, ProjectileComponent projectile, EntityUid target, Vector2i into, Vector2i stepped)
    {
        var mob = HasComp<MobStateComponent>(target);
        var silicon = HasComp<BorgChassisComponent>(target);
        var targetTile = TileOf(bullet, target) ?? into;
        var worldDirection = World(bullet, Centre(into)) - World(bullet, Centre(bullet.Tile));
        var speed = (float) (1 / bullet.Interval.TotalSeconds);

        _projectiles.VgCollide(uid, projectile, target, worldDirection.LengthSquared() > 0 ? Vector2.Normalize(worldDirection) * speed : Vector2.Zero, vg: true);
        bullet.Passed.Add(target);

        if (TerminatingOrDeleted(uid))
            return false;

        // An SS14 reflection gives the shot a new velocity: it flies its new way from here (vg13 rebound()).
        if (TryComp<PhysicsComponent>(uid, out var physics) && physics.LinearVelocity.LengthSquared() > 0.0001f)
        {
            var newVelocity = physics.LinearVelocity;
            bullet.Reflected = true;
            Aim(uid, bullet, new MapCoordinates(World(bullet, Centre(bullet.Tile)), bullet.Map), newVelocity);
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
            Place(uid, bullet);
            return true;
        }

        // vg13 PROJECTILE_COLLISION_MISS: the shot goes on past them, through their tile.
        if (_armor.ShotMissed && !projectile.ProjectileSpent)
        {
            MoveInto(uid, bullet, into);
            return true;
        }

        Impact(bullet, target, targetTile, stepped, mob && !silicon);

        if (projectile.ProjectileSpent || EntityManager.IsQueuedForDeletion(uid))
            return false;

        // Through it (SS14 penetration): on into its tile.
        MoveInto(uid, bullet, into);
        return true;
    }

    private void MoveInto(EntityUid uid, VgBulletComponent bullet, Vector2i tile)
    {
        if (bullet.Tile == tile)
            return;

        bullet.Tile = tile;
        Place(uid, bullet);
    }

    /// <summary>
    ///     vg13 to_bump(): the impact on the tile hit, half a tile toward where the shot came from, for three deciseconds,
    ///     and its sound.
    /// </summary>
    private void Impact(VgBulletComponent bullet, EntityUid target, Vector2i tile, Vector2i stepped, bool flesh)
    {
        var at = Centre(tile) - (Vector2) stepped * 0.5f;
        var coordinates = bullet.Frame is { } frame
            ? new EntityCoordinates(frame, at)
            : new EntityCoordinates(_maps.GetMapOrInvalid(bullet.Map), at);
        if (!coordinates.IsValid(EntityManager))
            return;

        Spawn(flesh ? "VgProjectileImpactMob" : "VgProjectileImpactSolid", coordinates);
        _audio.PlayPvs(flesh ? MobImpact : SolidImpact, coordinates, ImpactParams);
    }

    /// <summary>vg13 update_pixel(): drawn where its tile's middle falls on the line it was fired along.</summary>
    private void Place(EntityUid uid, VgBulletComponent bullet)
    {
        var centre = Centre(bullet.Tile);
        var along = Vector2.Dot(centre - bullet.Origin, bullet.Direction);
        _transform.SetWorldPosition(uid, World(bullet, bullet.Origin + bullet.Direction * along));
    }

    private static Vector2 Centre(Vector2i tile) => new(tile.X + 0.5f, tile.Y + 0.5f);

    private Vector2 World(VgBulletComponent bullet, Vector2 local)
    {
        if (bullet.Frame is not { } frame || TerminatingOrDeleted(frame))
            return local;

        return Vector2.Transform(local, _transform.GetWorldMatrix(frame));
    }

    private Vector2i? TileOf(VgBulletComponent bullet, EntityUid uid)
    {
        if (!TryComp<TransformComponent>(uid, out var xform) || xform.MapID != bullet.Map)
            return null;

        if (bullet.Frame is { } frame && TryComp<MapGridComponent>(frame, out var grid))
        {
            var local = Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(frame));
            return new Vector2i((int) MathF.Floor(local.X / grid.TileSize), (int) MathF.Floor(local.Y / grid.TileSize));
        }

        var pos = _transform.GetWorldPosition(xform);
        return new Vector2i((int) MathF.Floor(pos.X), (int) MathF.Floor(pos.Y));
    }
}

/// <summary>
///     A vg13 shot in flight (<see cref="VgBulletSystem"/>). Server-only.
/// </summary>
[RegisterComponent]
public sealed partial class VgBulletComponent : Component
{
    /// <summary>The grid whose tiles it steps on; null for the map's own one-metre tiles.</summary>
    [ViewVariables]
    public EntityUid? Frame;

    [ViewVariables]
    public MapId Map;

    [ViewVariables]
    public Vector2i Tile;

    public VgBresenham Steps;

    /// <summary>Where the line it is drawn on starts, and its way, in the frame's coordinates.</summary>
    [ViewVariables]
    public Vector2 Origin;

    [ViewVariables]
    public Vector2 Direction;

    /// <summary>vg13 projectile_speed: time between steps along its longer axis.</summary>
    [ViewVariables]
    public TimeSpan Interval;

    [ViewVariables]
    public TimeSpan NextStep;

    [ViewVariables]
    public int Taken;

    /// <summary>vg13 original: what was clicked.</summary>
    [ViewVariables]
    public EntityUid? Original;

    /// <summary>vg13 firer.</summary>
    [ViewVariables]
    public EntityUid? FiredBy;

    [ViewVariables]
    public bool Reflected;

    /// <summary>vg13 permutated: what it has passed through or missed.</summary>
    public readonly HashSet<EntityUid> Passed = new();

    /// <summary>What SS14 physics says the shot collides with.</summary>
    public int Mask;
}
