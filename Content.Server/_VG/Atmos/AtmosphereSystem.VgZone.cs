using Content.Server.Atmos.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;

namespace Content.Server.Atmos.EntitySystems;

/// <summary>
///     vg13 ZAS zones for fires: in vg13 a room is one zone with one mixture, so a fire heats and pressurises the whole
///     room evenly and nothing blows around inside it. SS14 keeps a mixture per tile and evens a room out in steps, so a
///     fire's tile sits hundreds of kPa above the rest of the room until the next step, and airflow throws people
///     about. <see cref="VgShareZone"/> pools the air of the room around a tile and spreads it evenly.
/// </summary>
public sealed partial class AtmosphereSystem
{
    /// <summary>The most tiles pooled as one room; bigger areas are left to SS14's own equalization.</summary>
    public const int VgMaxZoneTiles = 1500;

    private readonly Queue<TileAtmosphere> _vgZoneQueue = new();
    private readonly List<TileAtmosphere> _vgZoneTiles = new();
    private readonly float[] _vgZoneMoles = new float[Atmospherics.AdjustedNumberOfGases];

    /// <summary>
    ///     Pools the air of the zone around <paramref name="start"/>: the tiles air reaches without crossing a door
    ///     (vg13's ZONE_BLOCKED: zones end at doors, open or shut), wall or anything else airtight. Leaves it alone if
    ///     the zone is open to space or a map's air, as SS14 already vents that, or is bigger than
    ///     <see cref="VgMaxZoneTiles"/>. Fills <paramref name="zone"/> with the tiles it covered.
    /// </summary>
    public bool VgShareZone(Entity<GridAtmosphereComponent?> grid, Vector2i start, HashSet<Vector2i> zone)
    {
        zone.Clear();
        if (!Resolve(grid, ref grid.Comp, false) || !grid.Comp.Tiles.TryGetValue(start, out var first) ||
            first.Air == null || first.Air.Immutable || VgZoneBoundary(grid, start))
        {
            return false;
        }

        _vgZoneQueue.Clear();
        _vgZoneTiles.Clear();
        _vgZoneQueue.Enqueue(first);
        zone.Add(start);
        var open = false;
        while (_vgZoneQueue.TryDequeue(out var tile))
        {
            if (tile.Air == null || tile.Space || tile.MapAtmosphere || tile.NoGridTile || tile.Air.Immutable)
            {
                open = true;
                break;
            }

            _vgZoneTiles.Add(tile);
            if (_vgZoneTiles.Count > VgMaxZoneTiles)
                return false;

            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                var direction = (AtmosDirection) (1 << i);
                if (!tile.AdjacentBits.IsFlagSet(direction) || tile.AdjacentTiles[i] is not { } next ||
                    zone.Contains(next.GridIndices))
                {
                    continue;
                }

                if (next.Air == null || next.Space || next.MapAtmosphere || next.NoGridTile || next.Air.Immutable)
                {
                    open = true;
                    break;
                }

                // A door's tile is a zone of its own in vg13; the rooms either side don't mix through it here.
                if (VgZoneBoundary(grid, next.GridIndices))
                    continue;

                zone.Add(next.GridIndices);
                _vgZoneQueue.Enqueue(next);
            }

            if (open)
                break;
        }

        if (open || _vgZoneTiles.Count < 2)
            return false;

        // One mixture for the zone: every gas and all the heat, shared out by volume.
        Array.Clear(_vgZoneMoles);
        var volume = 0f;
        var energy = 0f;
        var heatCapacity = 0f;
        foreach (var tile in _vgZoneTiles)
        {
            var air = tile.Air!;
            for (var g = 0; g < Atmospherics.AdjustedNumberOfGases; g++)
            {
                _vgZoneMoles[g] += air.Moles[g];
            }

            var capacity = GetHeatCapacity(air, true);
            heatCapacity += capacity;
            energy += capacity * air.Temperature;
            volume += air.Volume;
        }

        if (volume <= 0)
            return false;

        var temperature = heatCapacity > Atmospherics.MinimumHeatCapacity ? energy / heatCapacity : Atmospherics.TCMB;
        foreach (var tile in _vgZoneTiles)
        {
            var air = tile.Air!;
            var share = air.Volume / volume;
            for (var g = 0; g < Atmospherics.AdjustedNumberOfGases; g++)
            {
                air.Moles[g] = _vgZoneMoles[g] * share;
            }

            air.Temperature = temperature;
            InvalidateVisuals(grid.Owner, tile.GridIndices);
        }

        return true;
    }

    private bool VgZoneBoundary(EntityUid grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, Comp<Robust.Shared.Map.Components.MapGridComponent>(grid), tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<AirtightComponent>(uid))
                return true;
        }

        return false;
    }
}
