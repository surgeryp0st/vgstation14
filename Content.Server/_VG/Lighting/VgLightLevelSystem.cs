using System.Numerics;
using Content.Shared.Examine;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Lighting;

/// <summary>
///     vg13 turf.get_lumcount(), 0 to 1, for code that needs the light level on the server (dionae, nymphs, walking
///     mushrooms, the sounds in the dark). SS14's server has no light map, so this works vg13's out for one tile when
///     asked (code/modules/lighting): every light source lights the four corners of each turf it can see within its
///     range, by <c>power * (1 - sqrt(dx² + dy² + LIGHTING_HEIGHT) / max(1, range))</c> a colour channel, and a
///     turf's lumcount is the mean of its corners' channels. A point light's radius, energy and colour are vg13's
///     light_range, light_power and light_color (vg13's lights are ported with those numbers).
/// </summary>
public sealed class VgLightLevelSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>vg13 LIGHTING_HEIGHT: how far off the ground light sources are.</summary>
    private const float LightingHeight = 1f;

    /// <summary>vg13: a turf with no lighting overlay (space) counts as half lit.</summary>
    private const float Unlit = 0.5f;

    private const float MaxReach = 16f;
    private readonly HashSet<Entity<PointLightComponent>> _lights = new();
    private readonly Dictionary<Vector2i, bool> _seen = new();

    /// <summary>
    ///     The light on the tile a thing is on. vg13 callers treat anything not on a turf (in a locker, in someone's
    ///     hand) as unlit themselves.
    /// </summary>
    public float GetLumcount(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return Unlit;

        return GetLumcount((grid, gridComp), _map.TileIndicesFor(grid, gridComp, xform.Coordinates));
    }

    public float GetLumcount(MapCoordinates coords)
    {
        if (!_map.TryFindGridAt(coords, out var grid, out var gridComp))
            return Unlit;

        return GetLumcount((grid, gridComp), _map.TileIndicesFor(grid, gridComp, coords));
    }

    public float GetLumcount(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return Unlit;

        var size = grid.Comp.TileSize;
        var mapId = Transform(grid).MapID;
        var centre = _map.GridTileToWorldPos(grid, grid.Comp, tile);
        var inverse = _transform.GetInvWorldMatrix(grid);

        _lights.Clear();
        _lookup.GetEntitiesInRange(new MapCoordinates(centre, mapId), MaxReach, _lights);

        var total = 0f;
        foreach (var (uid, light) in _lights)
        {
            // A light put away in a bag or a locker lights nothing.
            if (!light.Enabled || light.ContainerOccluded || light.Radius <= 0 || light.Energy <= 0)
                continue;

            var position = _transform.GetMapCoordinates(uid);
            if (position.MapId != mapId)
                continue;

            // vg13 lights shine from their turf.
            var local = Vector2.Transform(position.Position, inverse) / size;
            var source = new Vector2i((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y));
            var sourceWorld = new MapCoordinates(_map.GridTileToWorldPos(grid, grid.Comp, source), mapId);

            // vg13 view(light_range, source_turf): whole tiles, as BYOND's view() counts them.
            var reach = Math.Max(1, (int) MathF.Floor(light.Radius));
            if (Math.Abs(tile.X - source.X) > reach + 1 || Math.Abs(tile.Y - source.Y) > reach + 1)
                continue;

            var channels = light.Color.R + light.Color.G + light.Color.B;
            _seen.Clear();
            for (var cx = 0; cx <= 1; cx++)
            {
                for (var cy = 0; cy <= 1; cy++)
                {
                    // A corner is lit when any of the four turfs around it is in the source's view.
                    if (!CornerSeen(grid, mapId, sourceWorld, source, reach, tile.X + cx, tile.Y + cy))
                        continue;

                    var dx = tile.X + cx - (source.X + 0.5f);
                    var dy = tile.Y + cy - (source.Y + 0.5f);
                    var falloff = 1 - Math.Clamp(MathF.Sqrt(dx * dx + dy * dy + LightingHeight) / MathF.Max(1, light.Radius), 0, 1);
                    total += light.Energy * falloff * channels;
                }
            }
        }

        // Four corners of three channels each.
        return Math.Clamp(total / 12, 0f, 1f);
    }

    /// <summary>
    ///     Whether any of the four tiles sharing the corner at (<paramref name="x"/>, <paramref name="y"/>) (its
    ///     north-east tile's indices) is in the light's view.
    /// </summary>
    private bool CornerSeen(Entity<MapGridComponent> grid, MapId mapId, MapCoordinates sourceWorld, Vector2i source, int reach, int x, int y)
    {
        for (var tx = x - 1; tx <= x; tx++)
        {
            for (var ty = y - 1; ty <= y; ty++)
            {
                var tile = new Vector2i(tx, ty);
                if (Math.Abs(tx - source.X) > reach || Math.Abs(ty - source.Y) > reach)
                    continue;

                if (!_seen.TryGetValue(tile, out var seen))
                {
                    // Something opaque is seen itself, and hides what is behind it.
                    var world = new MapCoordinates(_map.GridTileToWorldPos(grid, grid.Comp, tile), mapId);
                    seen = tile == source || _examine.InRangeUnOccluded(sourceWorld, world, 0, null);
                    _seen[tile] = seen;
                }

                if (seen)
                    return true;
            }
        }

        return false;
    }
}
