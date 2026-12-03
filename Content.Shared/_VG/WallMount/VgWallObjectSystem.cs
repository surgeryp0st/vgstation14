using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._VG.WallMount;

public sealed class VgWallObjectSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _xform = default!;

    /// <summary>
    ///     vg13 Adjacent() for a wall object: false when <paramref name="user"/>'s turf is more than one tile from the
    ///     object's turf. Things that aren't vg13 wall objects, or aren't on the same grid, are left to SS14's check.
    /// </summary>
    public bool IsAdjacent(EntityUid user, EntityUid target, EntityCoordinates targetCoordinates)
    {
        if (!HasComp<VgWallObjectComponent>(target))
            return true;

        var userXform = Transform(user);
        if (userXform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return true;

        var targetGrid = _xform.GetGrid(targetCoordinates);
        if (targetGrid != grid)
            return true;

        var a = _map.TileIndicesFor(grid, gridComp, userXform.Coordinates);
        var b = _map.TileIndicesFor(grid, gridComp, targetCoordinates);
        return Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Y - b.Y) <= 1;
    }
}
