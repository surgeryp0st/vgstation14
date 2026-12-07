using System.Numerics;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Interaction;

/// <summary>
///     vg13 Adjacent() (code/_onclick/adjacent.dm), the reach of every click: the target's turf is the user's or one of
///     the eight around it, with nothing in the way. A cardinal neighbour is cut off by a border object (directional
///     window, windoor) between the two turfs; a diagonal one is reached through either corner turf that isn't blocked
///     by something dense (tables and racks don't block). A multi-tile thing is reached from around any of its turfs;
///     something in a container is reached where its outermost holder is, and always when that holder is the user.
/// </summary>
public sealed class VgAdjacencySystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<EntityUid> _onTile = new();

    // BYOND dirs.
    private const int North = 1, South = 2, East = 4, West = 8;

    /// <summary>
    ///     Whether <paramref name="user"/> is Adjacent() to <paramref name="target"/>. Returns false when vg13's rule
    ///     doesn't apply (not on one grid), leaving the check to SS14's range.
    /// </summary>
    public bool TryAdjacent(EntityUid user, EntityUid target, EntityCoordinates targetCoordinates, out bool adjacent)
    {
        adjacent = true;

        // neighbor == loc, and storage: what's in a container is where its outermost holder is.
        var holder = target;
        while (_container.TryGetContainingContainer(holder, out var container))
        {
            holder = container.Owner;
            if (holder == user)
                return true;
        }

        if (holder == user)
            return true;

        if (!TryUserTile(user, out var grid, out var userTile))
            return false;

        var targetMap = holder == target
            ? _xform.ToMapCoordinates(targetCoordinates)
            : _xform.GetMapCoordinates(holder);
        if (!_map.TryFindGridAt(targetMap, out var targetGrid, out _) || targetGrid != grid.Owner)
            return false;

        foreach (var tile in TargetTiles(holder, grid, targetMap.Position))
        {
            if (TurfAdjacent(grid, tile, userTile, holder, user))
                return true;
        }

        adjacent = false;
        return true;
    }

    /// <summary>
    ///     Adjacent() to a turf (a click on the floor).
    /// </summary>
    public bool TryAdjacent(EntityUid user, MapCoordinates target, out bool adjacent)
    {
        adjacent = true;
        if (!TryUserTile(user, out var grid, out var userTile))
            return false;

        if (!_map.TryFindGridAt(target, out var targetGrid, out _) || targetGrid != grid.Owner)
            return false;

        adjacent = TurfAdjacent(grid, _map.WorldToTile(grid, grid, target.Position), userTile, null, user);
        return true;
    }

    /// <summary>
    ///     A world position pulled back onto the user's turf or the eight around it. SS14 puts a dropped thing up to 1.5
    ///     tiles towards the pointer, which is the far border of the next turf: north and east that border belongs to
    ///     the turf beyond, out of reach.
    /// </summary>
    public Vector2 ClampToReach(EntityUid user, Vector2 worldPos)
    {
        if (!TryUserTile(user, out var grid, out var tile))
            return worldPos;

        const float inset = 0.05f;
        var size = grid.Comp.TileSize;
        var local = Vector2.Transform(worldPos, _xform.GetInvWorldMatrix(grid));
        var clamped = new Vector2(
            Math.Clamp(local.X, (tile.X - 1) * size + inset, (tile.X + 2) * size - inset),
            Math.Clamp(local.Y, (tile.Y - 1) * size + inset, (tile.Y + 2) * size - inset));
        return clamped == local ? worldPos : Vector2.Transform(clamped, _xform.GetWorldMatrix(grid));
    }

    private bool TryUserTile(EntityUid user, out Entity<MapGridComponent> grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        var pos = _xform.GetMapCoordinates(user);
        if (!_map.TryFindGridAt(pos, out var gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        tile = _map.WorldToTile(gridUid, gridComp, pos.Position);
        return true;
    }

    /// <summary>
    ///     The turfs a thing covers (vg13 locs): one for most, every tile under its body for big anchored things.
    /// </summary>
    private IEnumerable<Vector2i> TargetTiles(EntityUid uid, Entity<MapGridComponent> grid, Vector2 worldPos)
    {
        var center = _map.WorldToTile(grid, grid, worldPos);
        var xform = Transform(uid);
        if (!xform.Anchored || xform.ParentUid != grid.Owner)
        {
            yield return center;
            yield break;
        }

        var box = _lookup.GetAABBNoContainer(uid, xform.LocalPosition, xform.LocalRotation);
        var min = new Vector2i((int) MathF.Floor(box.Left + 0.05f), (int) MathF.Floor(box.Bottom + 0.05f));
        var max = new Vector2i((int) MathF.Floor(box.Right - 0.05f), (int) MathF.Floor(box.Top - 0.05f));
        if (max.X < min.X || max.Y < min.Y || (min == max))
        {
            yield return center;
            yield break;
        }

        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
            yield return new Vector2i(x, y);
    }

    /// <summary>
    ///     vg13 /turf/Adjacent(neighbor, target): <paramref name="src"/> is the target's turf, <paramref name="from"/>
    ///     the user's.
    /// </summary>
    private bool TurfAdjacent(Entity<MapGridComponent> grid, Vector2i src, Vector2i from, EntityUid? target, EntityUid user)
    {
        if (src == from)
            return true;

        var dx = src.X - from.X;
        var dy = src.Y - from.Y;
        if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1)
            return false;

        // Non-diagonal: no border blockages on either side.
        if (dx == 0 || dy == 0)
        {
            return ClickCross(grid, from, DirTo(from, src), true, null, user) &&
                   ClickCross(grid, src, DirTo(src, from), true, target, user);
        }

        // Diagonal: through either corner turf.
        var inDir = DirTo(from, src);
        foreach (var d in new[] { inDir & 3, inDir & 12 })
        {
            if (!ClickCross(grid, from, d, true, null, user))
                continue; // could not leave the user's turf that way

            var t1 = from + Step(d);
            if (!ClickCross(grid, t1, DirTo(t1, from) | DirTo(t1, src), false, null, user))
                continue; // couldn't enter or couldn't leave the corner turf

            if (!ClickCross(grid, src, DirTo(src, t1), true, target, user))
                continue; // could not enter the target's turf

            return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 /turf/ClickCross(): whether the air between this turf and the <paramref name="dirs"/> side is free. A dense
    ///     border object facing that way blocks; with <paramref name="borderOnly"/> false, so does anything dense that
    ///     isn't a table or the like (vg13 throwpass). Mobs never block (vg13 only looks at objects).
    /// </summary>
    private bool ClickCross(Entity<MapGridComponent> grid, Vector2i tile, int dirs, bool borderOnly, EntityUid? target, EntityUid user)
    {
        _onTile.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _onTile, -0.02f, LookupFlags.Dynamic | LookupFlags.Static, grid);
        foreach (var ent in _onTile)
        {
            if (ent == target || ent == user || !IsDense(ent) || HasComp<MobStateComponent>(ent) ||
                HasComp<PlaceableSurfaceComponent>(ent))
            {
                continue;
            }

            var xform = Transform(ent);
            if (xform.ParentUid != grid.Owner)
                continue;

            var border = BorderDirs(ent, xform, tile);
            if (border != 0)
            {
                if ((border & dirs) != 0)
                    return false;
            }
            else if (!borderOnly)
            {
                return false;
            }
        }

        return true;
    }

    private bool IsDense(EntityUid uid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var physics) || !physics.CanCollide ||
            !TryComp<FixturesComponent>(uid, out var fixtures))
        {
            return false;
        }

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     The sides of its turf a border object (one whose body doesn't cover the middle of the turf) sits on, as BYOND
    ///     dirs; 0 for something that fills the turf.
    /// </summary>
    private int BorderDirs(EntityUid uid, TransformComponent xform, Vector2i tile)
    {
        // The solid part only: the whole entity's bounds also cover non-hard fixtures.
        if (!TryComp<FixturesComponent>(uid, out var fixtures))
            return 0;
        var transform = new Robust.Shared.Physics.Transform(xform.LocalPosition, xform.LocalRotation);
        Box2? solid = null;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard || (fixture.CollisionLayer & (int) CollisionGroup.MobMask) == 0)
                continue;
            for (var i = 0; i < fixture.Shape.ChildCount; i++)
            {
                var aabb = fixture.Shape.ComputeAABB(transform, i);
                solid = solid?.Union(aabb) ?? aabb;
            }
        }
        if (solid is not { } box)
            return 0;
        var middle = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        if (box.Contains(middle))
            return 0;

        var offset = box.Center - middle;
        var dirs = 0;
        if (offset.X > 0.2f)
            dirs |= East;
        else if (offset.X < -0.2f)
            dirs |= West;
        if (offset.Y > 0.2f)
            dirs |= North;
        else if (offset.Y < -0.2f)
            dirs |= South;
        return dirs;
    }

    private static int DirTo(Vector2i from, Vector2i to)
    {
        var dir = 0;
        if (to.Y > from.Y)
            dir |= North;
        else if (to.Y < from.Y)
            dir |= South;
        if (to.X > from.X)
            dir |= East;
        else if (to.X < from.X)
            dir |= West;
        return dir;
    }

    private static Vector2i Step(int dir)
    {
        var x = (dir & East) != 0 ? 1 : (dir & West) != 0 ? -1 : 0;
        var y = (dir & North) != 0 ? 1 : (dir & South) != 0 ? -1 : 0;
        return new Vector2i(x, y);
    }
}
