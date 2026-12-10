// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Areas;

/// <summary>vg13's areas: which area a tile of a converted map is in (<see cref="VgAreaMapComponent"/>).</summary>
public sealed class VgAreaSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The area of a grid tile, or null where the grid knows no areas or the tile is outside the map.</summary>
    public VgArea? GetArea(Entity<VgAreaMapComponent?> grid, Vector2i tile)
    {
        if (!Resolve(grid, ref grid.Comp, false))
            return null;
        var comp = grid.Comp;
        var indices = Indices(comp);
        if (comp.Width <= 0 || tile.X < 0 || tile.X >= comp.Width || tile.Y < 0)
            return null;
        var at = tile.Y * comp.Width + tile.X;
        return at < indices.Length && indices[at] < comp.Areas.Count ? comp.Areas[indices[at]] : null;
    }

    /// <summary>vg13 get_area(): the area something is in.</summary>
    public VgArea? GetArea(EntityUid uid)
    {
        return TryGetTile(uid, out var grid, out var tile) ? GetArea((grid, null), tile) : null;
    }

    /// <summary>vg13 locate(/area/...): the area of that type on any map, or the first of its subtypes.</summary>
    public VgArea? FindArea(string path)
    {
        VgArea? child = null;
        var query = EntityQueryEnumerator<VgAreaMapComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            foreach (var area in comp.Areas)
            {
                if (area.Path == path)
                    return area;
                if (child == null && area.Path.StartsWith(path + "/"))
                    child = area;
            }
        }
        return child;
    }

    /// <summary>The grid tile something is on.</summary>
    public bool TryGetTile(EntityUid uid, out EntityUid grid, out Vector2i tile)
    {
        grid = default;
        tile = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var mapGrid))
            return false;
        grid = gridUid;
        tile = _map.CoordinatesToTile(gridUid, mapGrid, _transform.GetMapCoordinates(uid, xform));
        return true;
    }

    /// <summary>Every grid tile of the areas matching <paramref name="match"/>.</summary>
    public List<Vector2i> TilesOf(VgAreaMapComponent comp, Func<VgArea, bool> match)
    {
        var tiles = new List<Vector2i>();
        if (comp.Width <= 0)
            return tiles;
        var indices = Indices(comp);
        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] < comp.Areas.Count && match(comp.Areas[indices[i]]))
                tiles.Add(new Vector2i(i % comp.Width, i / comp.Width));
        }
        return tiles;
    }

    /// <summary>The vg13 turf (x, y) of a grid tile: what vg13 shows as coordinates.</summary>
    public Vector2i Turf(VgAreaMapComponent comp, Vector2i tile) => tile + comp.Origin;

    public int Height(VgAreaMapComponent comp) => comp.Width <= 0 ? 0 : Indices(comp).Length / comp.Width;

    private static ushort[] Indices(VgAreaMapComponent comp)
    {
        if (comp.Indices != null)
            return comp.Indices;

        var list = new List<ushort>();
        foreach (var run in comp.Tiles.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var star = run.IndexOf('*');
            if (star < 0 || !ushort.TryParse(run.AsSpan(0, star), out var index) || !int.TryParse(run.AsSpan(star + 1), out var count))
                continue;
            for (var i = 0; i < count; i++)
            {
                list.Add(index);
            }
        }
        return comp.Indices = list.ToArray();
    }

    /// <summary>Gives a grid these areas (a shuttle's, moved onto a new grid of its own).</summary>
    public void SetAreas(EntityUid grid, Vector2i origin, int width, List<VgArea> areas, string tiles)
    {
        var map = EnsureComp<VgAreaMapComponent>(grid);
        map.Origin = origin;
        map.Width = width;
        map.Areas = areas;
        map.Tiles = tiles;
        map.Indices = null;
    }
}
