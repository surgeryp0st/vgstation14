using System.Linq;
using System.Numerics;
using Content.Server._VG.Atmos;
using Content.Server.Atmos.Components;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.CCVar;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Reactions;
using Content.Shared.Doors.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Server.Atmos.EntitySystems;

/// <summary>
///     vg13's ZAS (code/modules/ZAS, code/controllers/subsystem/air.dm) in place of SS14's tile-by-tile atmos.
///     <para>
///     A zone is the tiles air reaches without crossing a door, and has one mixture: anything a tile's air takes or
///     gets is the zone's on its next update. Zones meet at edges: doors (open ones let air through, shut ones don't),
///     breaches to space or a map's air, and openings onto another grid's zone (a docked shuttle). Every 2 s (vg13's
///     air tick) each active edge moves a share of the difference across it by vg13's sharing table, blows things in
///     its zones toward the low side (vg13 airflow) and, once the two sides are alike, either merges the zones (no
///     door between) or sleeps until one changes.
///     </para>
///     <para>
///     Each member tile's own <see cref="GasMixture"/> holds its share of the zone's air by volume, so SS14 code
///     that reads or changes a tile's air works as before; the zone pools them every atmos cycle and writes the
///     result back. Runs in place of SS14's Monstermos, LINDA, excited groups and space wind (the TileEqualize step
///     of <see cref="ProcessAtmosphere"/>), with <see cref="VgCCVars.Zas"/>.
///     </para>
/// </summary>
public sealed partial class AtmosphereSystem
{
    /// <summary>vg13 SSair wait.</summary>
    public static readonly TimeSpan VgZasTick = TimeSpan.FromSeconds(2);

    /// <summary>vg13 sharing_lookup_table: the share of the difference moved per tick by 1 to 6+ connections.</summary>
    private static readonly float[] VgSharingTable = { 0.30f, 0.40f, 0.48f, 0.54f, 0.60f, 0.66f };

    // vg13 __DEFINES/atmos.dm
    private const float VgMinimumAirRatioToSuspend = 0.05f;
    private const float VgMinimumAirToSuspend = Atmospherics.MolesCellStandard / Atmospherics.CellVolume * VgMinimumAirRatioToSuspend;
    private const float VgMinimumTemperatureRatioToSuspend = 0.012f;
    private const float VgMinimumTemperatureDeltaToSuspend = 4;
    private const float VgMinimumPressureDeltaToSuspend = 0.1f;
    private const float VgMinimumPressureRatioToSuspend = 0.05f;

    /// <summary>vg13 world.view: airflow only blows things toward connections this close.</summary>
    private const int VgAirflowRange = 7;

    public bool VgZasEnabled { get; private set; }

    private sealed class VgZasGrid
    {
        public readonly HashSet<VgZone> Zones = new();
        public readonly HashSet<TileAtmosphere> Dirty = new();
        public readonly HashSet<VgZone> Broken = new();
        public bool FullRebuild = true;
        public TimeSpan NextTick;
    }

    private readonly Dictionary<EntityUid, VgZasGrid> _vgZas = new();
    private readonly HashSet<TileAtmosphere> _vgUnzoned = new();
    private readonly HashSet<TileAtmosphere> _vgVisited = new();
    private readonly Queue<TileAtmosphere> _vgQueue = new();
    private readonly List<TileAtmosphere> _vgMembers = new();
    private readonly List<(VgZone A, VgZone B)> _vgMerges = new();
    private readonly List<(VgZone Zone, VgZoneEdge Edge, float Differential)> _vgFlows = new();
    private List<Entity<MapGridComponent>> _vgGrids = new();
    private readonly GasMixture _vgReactSample = new(Atmospherics.CellVolume);
    private static readonly object VgSpaceKey = new();
    private TimeSpan _vgNextPrune;

    private void VgInitializeZas()
    {
        Subs.CVar(_cfg, VgCCVars.Zas, value =>
        {
            VgZasEnabled = value;
            foreach (var zas in _vgZas.Values)
            {
                zas.FullRebuild = true;
            }
        }, true);
    }

    private VgZasGrid VgGetZas(EntityUid grid)
    {
        if (!_vgZas.TryGetValue(grid, out var zas))
        {
            zas = new VgZasGrid();
            _vgZas[grid] = zas;
        }

        return zas;
    }

    /// <summary>A grid's ZAS zones, or null when ZAS is off or the grid has none yet.</summary>
    public IReadOnlyCollection<VgZone>? VgZones(EntityUid grid)
    {
        return VgZasEnabled && _vgZas.TryGetValue(grid, out var zas) ? zas.Zones : null;
    }

    /// <summary>A grid's simulated tiles (not the space around it).</summary>
    public IReadOnlyCollection<TileAtmosphere> VgAtmosTiles(EntityUid grid)
    {
        return _gridAtmosQuery.TryComp(grid, out var atmos) ? atmos.Tiles.Values : Array.Empty<TileAtmosphere>();
    }

    /// <summary>The zone a tile of a grid is in, for debugging and tests.</summary>
    public VgZone? VgGetZone(EntityUid grid, Vector2i tile)
    {
        return _gridAtmosQuery.TryComp(grid, out var atmos) && atmos.Tiles.TryGetValue(tile, out var t) &&
               t.VgZone is { Invalid: false } zone
            ? zone
            : null;
    }

    /// <summary>
    ///     Shares what was just done to a tile's air with the rest of its zone now rather than on the next atmos cycle
    ///     (a fire's heat: vg13 fires burn the zone's air).
    /// </summary>
    public void VgSpreadZone(EntityUid grid, Vector2i tile)
    {
        if (VgGetZone(grid, tile) is not { } zone || !VgPool(zone))
            return;

        VgWriteBack(zone);
    }

    /// <summary>Air waiting for a tile that is about to appear on a grid (a docking shuttle's turfs).</summary>
    private int? _vgSpaceTileId;

    /// <summary>
    ///     vg13's /turf/space (<c>VgSpace</c>, every empty square of a station's z-level grid): to atmos it is what an
    ///     empty square of a grid is, the map's air, kept only beside real tiles. ZAS has nothing to simulate there, so
    ///     the hundreds of thousands of them cost nothing.
    /// </summary>
    private bool VgIsSpaceTile(Tile tile)
    {
        _vgSpaceTileId ??= _tileDefinitionManager.TryGetDefinition("VgSpace", out var def) ? def.TileId : -1;
        return tile.TypeId == _vgSpaceTileId;
    }

    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), GasMixture> _vgSeeds = new();

    /// <summary>
    ///     Gives a tile that was just placed on <paramref name="grid"/> this air once the grid's atmosphere takes it in
    ///     (vg13 moves turfs with their air; a new SS14 tile starts as vacuum).
    /// </summary>
    public void VgSeedTileAir(EntityUid grid, Vector2i tile, GasMixture air)
    {
        _vgSeeds[(grid, tile)] = air.Clone();
        if (TryComp<GridAtmosphereComponent>(grid, out var atmos))
            atmos.InvalidatedCoords.Add(tile);
    }

    /// <summary>Called for each tile SS14 revalidates (its air, airtightness or neighbours changed).</summary>
    private void VgZasTileChanged(EntityUid grid, TileAtmosphere tile)
    {
        if (_vgSeeds.Remove((grid, tile.GridIndices), out var seed) && tile.Air is { Immutable: false } air)
        {
            air.CopyFrom(seed);
        }

        if (VgZasEnabled)
            VgGetZas(grid).Dirty.Add(tile);
    }

    #region Processing

    /// <summary>One atmos cycle of ZAS for a grid: zones follow its tiles, and every 2 s the edges share air.</summary>
    private void VgProcessZas(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent)
    {
        VgPruneGrids();

        var zas = VgGetZas(ent.Owner);
        if (zas.FullRebuild)
        {
            zas.FullRebuild = false;
            foreach (var zone in zas.Zones.ToArray())
            {
                VgErase(zas, zone);
            }

            zas.Dirty.Clear();
            foreach (var tile in ent.Comp1.Tiles.Values)
            {
                tile.VgZone = null;
                tile.VgDoor = false;
                tile.VgOpenDirections = AtmosDirection.Invalid;
                zas.Dirty.Add(tile);
            }
        }

        // What devices, mobs and fires did to the tiles' air since the last cycle is the zone's now.
        VgPoolAll(zas);

        if (zas.Dirty.Count > 0 || zas.Broken.Count > 0)
        {
            // Tiles hold their share before zones change around them.
            foreach (var zone in zas.Zones)
            {
                if (zone.Changed)
                    VgWriteBack(zone);
            }

            VgUpdateGeometry(ent, zas);
            VgPoolAll(zas);
        }

        VgUpdateEdges(ent, zas);

        var now = _gameTiming.CurTime;
        if (now >= zas.NextTick)
        {
            zas.NextTick = now + VgZasTick;
            VgTick(ent, zas);
        }

        foreach (var zone in zas.Zones)
        {
            if (zone.Changed)
                VgWriteBack(zone);
        }
    }

    private void VgPruneGrids()
    {
        var now = _gameTiming.CurTime;
        if (now < _vgNextPrune)
            return;

        _vgNextPrune = now + TimeSpan.FromSeconds(30);
        foreach (var (grid, zas) in _vgZas.ToArray())
        {
            if (!TerminatingOrDeleted(grid) && _gridAtmosQuery.HasComp(grid))
                continue;

            foreach (var zone in zas.Zones.ToArray())
            {
                VgErase(zas, zone);
            }

            _vgZas.Remove(grid);
        }
    }

    #endregion

    #region Tiles

    /// <summary>A tile of the grid's own air that a zone can hold (vg13 turf/simulated).</summary>
    private static bool VgSimulated(TileAtmosphere tile)
    {
        return tile.Air is { Immutable: false } && !tile.MapAtmosphere && !tile.NoGridTile && !tile.Space &&
               tile.AirtightData.BlockedDirections != AtmosDirection.All;
    }

    /// <summary>A tile of space or a map's air (vg13 unsimulated turf).</summary>
    private static bool VgOutside(TileAtmosphere tile)
    {
        return tile.Air != null && (tile.MapAtmosphere || tile.Space || tile.Air.Immutable);
    }

    private bool VgHasDoor(EntityUid grid, MapGridComponent gridComp, Vector2i indices)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid, gridComp, indices))
        {
            if (HasComp<DoorComponent>(uid))
                return true;
        }

        return false;
    }

    #endregion

    #region Zones

    /// <summary>
    ///     Sums the tiles' air into the zone's (vg13 zone air), marking it changed if a tile's air was changed since it
    ///     was written.
    /// </summary>
    private void VgPoolAll(VgZasGrid zas)
    {
        foreach (var zone in zas.Zones)
        {
            if (!VgPool(zone))
                zas.Broken.Add(zone);
        }
    }

    private bool VgPool(VgZone zone)
    {
        var air = zone.Air;
        var moles = air.Moles;
        Array.Clear(moles);
        var volume = 0f;
        var energy = 0f;
        var heatCapacity = 0f;
        var valid = true;
        foreach (var tile in zone.Tiles)
        {
            if (tile.VgZone != zone || tile.Air is not { Immutable: false } tileAir)
            {
                valid = false;
                continue;
            }

            for (var g = 0; g < moles.Length; g++)
            {
                moles[g] += tileAir.Moles[g];
            }

            var capacity = GetHeatCapacity(tileAir, true);
            heatCapacity += capacity;
            energy += capacity * tileAir.Temperature;
            volume += tileAir.Volume;
        }

        air.Volume = volume;
        air.Temperature = heatCapacity > Atmospherics.MinimumHeatCapacity ? energy / heatCapacity : Atmospherics.TCMB;

        if (!zone.Changed)
        {
            if (!VgClose(energy, zone.WrittenEnergy))
            {
                zone.Changed = true;
            }
            else
            {
                for (var g = 0; g < moles.Length; g++)
                {
                    if (VgClose(moles[g], zone.WrittenMoles[g]))
                        continue;

                    zone.Changed = true;
                    break;
                }
            }
        }

        return valid;
    }

    private static bool VgClose(float a, float b)
    {
        return MathF.Abs(a - b) <= 1e-4f * MathF.Max(1f, MathF.Max(MathF.Abs(a), MathF.Abs(b)));
    }

    /// <summary>Gives each tile its share of the zone's air by volume (vg13 return_air() on a zone turf).</summary>
    private void VgWriteBack(VgZone zone)
    {
        zone.Changed = false;
        var air = zone.Air;
        if (air.Volume <= 0 || zone.Invalid)
            return;

        // The gas overlays only need redoing when a tile's share changed enough to show.
        var invalidate = MathF.Abs(air.Temperature - zone.VisualTemperature) > 1f;
        var perCell = Atmospherics.CellVolume / air.Volume;
        for (var g = 0; g < Atmospherics.TotalNumberOfGases; g++)
        {
            var moles = air.Moles[g] * perCell;
            if (MathF.Abs(moles - zone.VisualMoles[g]) > MathF.Max(0.01f, zone.VisualMoles[g] * 0.02f))
                invalidate = true;
        }

        if (invalidate)
        {
            zone.VisualTemperature = air.Temperature;
            for (var g = 0; g < Atmospherics.TotalNumberOfGases; g++)
            {
                zone.VisualMoles[g] = air.Moles[g] * perCell;
            }
        }

        TryComp(zone.Grid, out GasTileOverlayComponent? overlay);
        var heatCapacity = 0f;
        foreach (var tile in zone.Tiles)
        {
            if (tile.Air is not { Immutable: false } tileAir)
                continue;

            var share = tileAir.Volume / air.Volume;
            for (var g = 0; g < air.Moles.Length; g++)
            {
                tileAir.Moles[g] = air.Moles[g] * share;
            }

            tileAir.Temperature = air.Temperature;
            heatCapacity += GetHeatCapacity(tileAir, true);
            if (invalidate && overlay != null)
                InvalidateVisuals((zone.Grid, overlay), tile.GridIndices);
        }

        air.Moles.CopyTo(zone.WrittenMoles, 0);
        zone.WrittenEnergy = heatCapacity * air.Temperature;
    }

    private VgZone VgNewZone(VgZasGrid zas, EntityUid grid)
    {
        var zone = new VgZone(grid);
        zas.Zones.Add(zone);
        return zone;
    }

    /// <summary>vg13 c_invalidate(): the zone stops; its tiles keep their air and are left zoneless.</summary>
    private void VgErase(VgZasGrid zas, VgZone zone)
    {
        zone.Invalid = true;
        zas.Zones.Remove(zone);
        foreach (var edge in zone.Edges.ToArray())
        {
            if (edge.B != null && edge.B != zone)
                edge.B.EdgesDirty = true;
            if (edge.A != zone)
                edge.A.EdgesDirty = true;
            VgRemoveEdge(edge);
        }

        foreach (var tile in zone.Tiles)
        {
            if (tile.VgZone == zone)
                tile.VgZone = null;
        }
    }

    /// <summary>vg13 merge(): the smaller zone joins the bigger, air and all.</summary>
    private void VgMerge(VgZasGrid zas, VgZone a, VgZone b)
    {
        if (a.Invalid || b.Invalid || a == b)
            return;

        var (keep, gone) = a.Tiles.Count >= b.Tiles.Count ? (a, b) : (b, a);
        foreach (var tile in gone.Tiles)
        {
            tile.VgZone = keep;
            keep.Tiles.Add(tile);
        }

        var volume = keep.Air.Volume + gone.Air.Volume;
        Merge(keep.Air, gone.Air);
        keep.Air.Volume = volume;
        gone.Tiles.Clear();
        VgErase(zas, gone);
        keep.EdgesDirty = true;
        keep.Changed = true;
    }

    #endregion

    #region Geometry

    /// <summary>
    ///     vg13 update_air_properties() for the tiles that changed: a tile cut off from its zone, or no longer air,
    ///     rebuilds the zone (a door's tile just leaves it); tiles with no zone join a neighbour's or start one. A door's
    ///     tile joins the first open neighbour's zone, but nothing joins a door's zone: zones end at doors.
    /// </summary>
    private void VgUpdateGeometry(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        VgZasGrid zas)
    {
        var (uid, atmos, _, gridComp, _) = ent;
        var rebuild = new HashSet<VgZone>(zas.Broken);
        zas.Broken.Clear();
        _vgUnzoned.Clear();

        foreach (var tile in zas.Dirty)
        {
            if (!atmos.Tiles.TryGetValue(tile.GridIndices, out var current) || current != tile)
            {
                if (tile.VgZone is { } stale)
                    rebuild.Add(stale);
                continue;
            }

            var simulated = VgSimulated(tile);
            var door = simulated && VgHasDoor(uid, gridComp, tile.GridIndices);
            var open = simulated ? tile.AdjacentBits : AtmosDirection.Invalid;

            if (tile.VgZone is { Invalid: false } zone)
            {
                if (!simulated)
                {
                    if (tile.VgDoor)
                        VgRemoveTile(zas, zone, tile);
                    else
                        rebuild.Add(zone);
                }
                else if (door != tile.VgDoor)
                {
                    rebuild.Add(zone);
                }
                else
                {
                    // Cut off from part of its own zone (a window built across it): the zone may have split.
                    var closed = tile.VgOpenDirections & ~open;
                    for (var i = 0; i < Atmospherics.Directions; i++)
                    {
                        var direction = (AtmosDirection) (1 << i);
                        if (!closed.IsFlagSet(direction) ||
                            !atmos.Tiles.TryGetValue(tile.GridIndices.Offset(direction), out var neighbour) ||
                            neighbour.VgZone != zone)
                        {
                            continue;
                        }

                        rebuild.Add(zone);
                        break;
                    }

                    zone.EdgesDirty = true;
                }
            }
            else
            {
                tile.VgZone = null;
            }

            tile.VgDoor = door;
            tile.VgOpenDirections = open;
            if (simulated && tile.VgZone == null)
                _vgUnzoned.Add(tile);

            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                if (atmos.Tiles.TryGetValue(tile.GridIndices.Offset((AtmosDirection) (1 << i)), out var neighbour) &&
                    neighbour.VgZone is { } neighbourZone)
                {
                    neighbourZone.EdgesDirty = true;
                }
            }
        }

        zas.Dirty.Clear();

        // vg13 rebuild(): the zone goes and its tiles are worked out again, each keeping its share of the air.
        foreach (var zone in rebuild)
        {
            if (zone.Invalid)
                continue;

            var tiles = zone.Tiles.ToArray();
            VgErase(zas, zone);
            foreach (var tile in tiles)
            {
                if (atmos.Tiles.TryGetValue(tile.GridIndices, out var current) && current == tile && VgSimulated(tile))
                {
                    tile.VgOpenDirections = tile.AdjacentBits;
                    _vgUnzoned.Add(tile);
                }
            }
        }

        // Rooms first: each run of zoneless tiles joined without doors is one zone, or joins a zone it touches.
        _vgVisited.Clear();
        foreach (var start in _vgUnzoned)
        {
            if (start.VgDoor || start.VgZone != null || !_vgVisited.Add(start))
                continue;

            VgZone? join = null;
            _vgMembers.Clear();
            _vgQueue.Clear();
            _vgQueue.Enqueue(start);
            while (_vgQueue.TryDequeue(out var tile))
            {
                _vgMembers.Add(tile);
                for (var i = 0; i < Atmospherics.Directions; i++)
                {
                    if (!tile.AdjacentBits.IsFlagSet((AtmosDirection) (1 << i)) || tile.AdjacentTiles[i] is not { } next)
                        continue;

                    if (next.VgZone is { Invalid: false } nextZone)
                    {
                        if (!next.VgDoor && join == null)
                            join = nextZone;
                        continue;
                    }

                    if (next.VgDoor || !VgSimulated(next) || !_vgVisited.Add(next))
                        continue;

                    next.VgOpenDirections = next.AdjacentBits;
                    _vgQueue.Enqueue(next);
                }
            }

            var target = join ?? VgNewZone(zas, uid);
            foreach (var member in _vgMembers)
            {
                member.VgZone = target;
                target.Tiles.Add(member);
            }

            target.EdgesDirty = true;
        }

        // Then doors: a door's tile joins the first open neighbour's zone (vg13 checks north, south, east, west).
        foreach (var tile in _vgUnzoned)
        {
            if (!tile.VgDoor || tile.VgZone != null)
                continue;

            VgZone? join = null;
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                if (tile.AdjacentBits.IsFlagSet((AtmosDirection) (1 << i)) &&
                    tile.AdjacentTiles[i] is { VgZone: { Invalid: false } neighbourZone })
                {
                    join = neighbourZone;
                    break;
                }
            }

            var target = join ?? VgNewZone(zas, uid);
            tile.VgZone = target;
            target.Tiles.Add(tile);
            target.EdgesDirty = true;
        }

        _vgUnzoned.Clear();
        _vgVisited.Clear();
    }

    /// <summary>vg13 zone remove(): a shut door's tile leaves its zone with its share of the air.</summary>
    private void VgRemoveTile(VgZasGrid zas, VgZone zone, TileAtmosphere tile)
    {
        zone.Tiles.Remove(tile);
        tile.VgZone = null;
        zone.EdgesDirty = true;
        if (zone.Tiles.Count == 0)
            VgErase(zas, zone);
    }

    #endregion

    #region Edges

    private void VgUpdateEdges(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        VgZasGrid zas)
    {
        for (var pass = 0; pass < 8; pass++)
        {
            var dirty = zas.Zones.Where(z => z.EdgesDirty).ToList();
            if (dirty.Count == 0)
                break;

            _vgMerges.Clear();
            foreach (var zone in dirty)
            {
                if (zone.Invalid)
                    continue;

                zone.EdgesDirty = false;
                VgRecomputeEdges(ent, zone);
            }

            foreach (var (a, b) in _vgMerges)
            {
                VgMerge(zas, a, b);
            }
        }
    }

    private void VgRemoveEdge(VgZoneEdge edge)
    {
        edge.A.Edges.Remove(edge);
        edge.B?.Edges.Remove(edge);
    }

    /// <summary>
    ///     vg13 connect() for every connection of a zone: one edge per neighbouring zone (counting its connections and
    ///     those with no door), the tiles open to the outside for <see cref="VgRefreshOutside"/>. Zones with a door-free
    ///     connection and alike air merge at once.
    /// </summary>
    private void VgRecomputeEdges(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        VgZone zone)
    {
        foreach (var edge in zone.Edges.ToArray())
        {
            if (edge.Kind == VgZoneEdgeKind.Zone || edge.A == zone)
                VgRemoveEdge(edge);
        }

        zone.OutsideFaces.Clear();
        var byZone = new Dictionary<VgZone, VgZoneEdge>();
        foreach (var tile in zone.Tiles)
        {
            for (var i = 0; i < Atmospherics.Directions; i++)
            {
                if (!tile.AdjacentBits.IsFlagSet((AtmosDirection) (1 << i)) || tile.AdjacentTiles[i] is not { } next ||
                    next.VgZone == zone)
                {
                    continue;
                }

                if (next.VgZone is { Invalid: false } other)
                {
                    if (!byZone.TryGetValue(other, out var edge))
                    {
                        edge = new VgZoneEdge { Kind = VgZoneEdgeKind.Zone, A = zone, B = other, Key = other };
                        byZone[other] = edge;
                    }

                    edge.Coefficient++;
                    if (!tile.VgDoor && !next.VgDoor)
                        edge.Direct++;
                    edge.ConnectingTiles.Add((ent.Owner, tile.GridIndices));
                }
                else if (VgOutside(next))
                {
                    zone.OutsideFaces.Add((tile, i));
                }
            }
        }

        foreach (var (other, edge) in byZone)
        {
            zone.Edges.Add(edge);
            other.Edges.Add(edge);
            edge.Sleeping = VgCompare(zone.Air, other.Air);
            if (edge.Direct > 0 && edge.Sleeping)
                _vgMerges.Add((zone, other));
        }

        VgRefreshOutside(ent, zone);
    }

    /// <summary>
    ///     The zone's openings to what isn't its grid's air: another grid's zone where one touches (a docked shuttle:
    ///     the grid with the lower id keeps the edge), otherwise space or the map's air, one edge for each kind of air
    ///     (vg13 connection_edge/unsimulated). Grids move, so this is redone every tick.
    /// </summary>
    private void VgRefreshOutside(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        VgZone zone)
    {
        var sleeping = new Dictionary<object, bool>();
        foreach (var edge in zone.Edges.ToArray())
        {
            if (edge.A != zone || edge.Kind == VgZoneEdgeKind.Zone)
                continue;

            sleeping[edge.Key] = edge.Sleeping;
            VgRemoveEdge(edge);
        }

        if (zone.OutsideFaces.Count == 0)
            return;

        var edges = new Dictionary<object, VgZoneEdge>();
        foreach (var (tile, i) in zone.OutsideFaces)
        {
            if (tile.VgZone != zone || tile.AdjacentTiles[i] is not { } next)
                continue;

            if (VgFindOtherGridTile(ent, tile, i, out var otherZone))
            {
                // The other grid's own tile is there: its zone if open toward us (and ours to keep), else a wall.
                if (otherZone == null || otherZone.Grid.CompareTo(ent.Owner) < 0)
                    continue;

                if (!edges.TryGetValue(otherZone, out var gridEdge))
                {
                    gridEdge = new VgZoneEdge { Kind = VgZoneEdgeKind.Grid, A = zone, B = otherZone, Key = otherZone };
                    edges[otherZone] = gridEdge;
                }

                gridEdge.Coefficient++;
                gridEdge.ConnectingTiles.Add((ent.Owner, tile.GridIndices));
                continue;
            }

            var key = next.Space ? VgSpaceKey : next.Air!;
            if (!edges.TryGetValue(key, out var edge))
            {
                edge = new VgZoneEdge
                {
                    Kind = VgZoneEdgeKind.Outside,
                    A = zone,
                    Outside = next.Air,
                    Key = key,
                };
                edges[key] = edge;
            }

            edge.Coefficient++;
            edge.ConnectingTiles.Add((ent.Owner, next.GridIndices));
        }

        foreach (var edge in edges.Values)
        {
            zone.Edges.Add(edge);
            edge.B?.Edges.Add(edge);
            edge.Sleeping = sleeping.TryGetValue(edge.Key, out var wasSleeping) ? wasSleeping : VgCompareEdge(edge);
        }
    }

    /// <summary>
    ///     Whether another grid has a tile where this tile opens onto its own grid's outside, and if so the zone of
    ///     that tile when it opens back toward this one (null if it's shut, a wall or has no zone).
    /// </summary>
    private bool VgFindOtherGridTile(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        TileAtmosphere tile, int direction, out VgZone? otherZone)
    {
        otherZone = null;
        var xform = ent.Comp4;
        if (xform.MapUid == null)
            return false;

        var tileSize = ent.Comp3.TileSize;
        var matrix = XformSystem.GetWorldMatrix(xform);
        var neighbour = tile.GridIndices.Offset((AtmosDirection) (1 << direction));
        var here = Vector2.Transform((tile.GridIndices + new Vector2(0.5f, 0.5f)) * tileSize, matrix);
        var there = Vector2.Transform((neighbour + new Vector2(0.5f, 0.5f)) * tileSize, matrix);

        _vgGrids.Clear();
        var box = Box2.CenteredAround(there, new Vector2(0.2f, 0.2f));
        _map.FindGridsIntersecting(xform.MapID, box, ref _vgGrids, approx: true, includeMap: false);
        foreach (var other in _vgGrids)
        {
            if (other.Owner == ent.Owner)
                continue;

            var indices = _map.WorldToTile(other.Owner, other.Comp, there);
            if (!_map.TryGetTileRef(other.Owner, other.Comp, indices, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            if (!_gridAtmosQuery.TryComp(other.Owner, out var otherAtmos) ||
                !otherAtmos.Tiles.TryGetValue(indices, out var otherTile) || !VgSimulated(otherTile))
            {
                return true;
            }

            // Open on its side toward us?
            var invMatrix = XformSystem.GetInvWorldMatrix(other.Owner);
            var local = Vector2.Transform(here, invMatrix) / other.Comp.TileSize -
                        (indices + new Vector2(0.5f, 0.5f));
            var back = MathF.Abs(local.X) > MathF.Abs(local.Y)
                ? local.X > 0 ? AtmosDirection.East : AtmosDirection.West
                : local.Y > 0 ? AtmosDirection.North : AtmosDirection.South;
            if (otherTile.AdjacentBits.IsFlagSet(back))
                otherZone = otherTile.VgZone is { Invalid: false } zone ? zone : null;
            return true;
        }

        return false;
    }

    #endregion

    #region Air

    /// <summary>
    ///     vg13 air tick: active edges share air and blow things about; zones that are alike merge or their edge
    ///     sleeps; zones react (vg13 reaction_tick) and wake sleeping edges whose sides have drifted apart.
    /// </summary>
    private void VgTick(Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent> ent,
        VgZasGrid zas)
    {
        var lightest = _cfg.GetCVar(VgCCVars.AirflowLightestPressure) / 100f * Atmospherics.OneAtmosphere;
        _vgFlows.Clear();
        _vgMerges.Clear();

        foreach (var zone in zas.Zones.ToArray())
        {
            if (zone.Invalid)
                continue;

            // Docked grids come and go.
            if (zone.OutsideFaces.Count > 0)
                VgRefreshOutside(ent, zone);

            foreach (var edge in zone.Edges.ToArray())
            {
                if (edge.A != zone || edge.Sleeping || zone.Invalid)
                    continue;

                if (edge.Kind == VgZoneEdgeKind.Outside)
                {
                    var outside = edge.Outside!;
                    var equivalent = VgShareSpace(zone.Air, outside, edge.Coefficient);
                    var differential = zone.Air.Pressure - outside.Pressure;
                    if (MathF.Abs(differential) >= lightest)
                        _vgFlows.Add((zone, edge, MathF.Abs(differential)));
                    zone.Changed = true;
                    if (equivalent)
                    {
                        VgCopyFrom(zone.Air, outside);
                        edge.Sleeping = true;
                    }

                    continue;
                }

                if (edge.B is not { Invalid: false } other)
                {
                    VgRemoveEdge(edge);
                    continue;
                }

                var crossGrid = edge.Kind == VgZoneEdgeKind.Grid;
                if (crossGrid && !VgPool(other))
                    continue;

                var alike = VgShareTiles(zone.Air, other.Air, edge.Coefficient);
                var difference = zone.Air.Pressure - other.Air.Pressure;
                if (MathF.Abs(difference) >= lightest)
                {
                    _vgFlows.Add((zone, edge, difference));
                    _vgFlows.Add((other, edge, -difference));
                }

                zone.Changed = true;
                other.Changed = true;
                if (alike)
                {
                    if (!crossGrid && edge.Direct > 0)
                    {
                        _vgMerges.Add((zone, other));
                    }
                    else
                    {
                        edge.Sleeping = true;
                        VgEqualizeSleeping(zone);
                    }
                }

                if (crossGrid)
                    VgWriteBack(other);
            }
        }

        foreach (var (a, b) in _vgMerges)
        {
            VgMerge(zas, a, b);
        }

        foreach (var zone in zas.Zones)
        {
            VgReact(zone);
            foreach (var edge in zone.Edges)
            {
                if (edge.A == zone && edge.Sleeping && !VgCompareEdge(edge))
                    edge.Sleeping = false;
            }
        }

        // vg13 airflow_push: atmos.space_wind switches airflow off.
        if (_vgFlows.Count > 0 && SpaceWind)
            VgApplyFlows();
        _vgFlows.Clear();
    }

    private bool VgCompareEdge(VgZoneEdge edge)
    {
        if (edge.Kind == VgZoneEdgeKind.Outside)
            return VgCompare(edge.A.Air, edge.Outside!);

        return edge.B is { Invalid: false } other && VgCompare(edge.A.Air, other.Air);
    }

    /// <summary>vg13 share_tiles(): moves part of the difference between two mixtures, more for more connections.</summary>
    private bool VgShareTiles(GasMixture a, GasMixture b, int connections)
    {
        var ratio = VgSharingTable[Math.Clamp(connections, 1, VgSharingTable.Length) - 1];
        var total = a.Volume + b.Volume;
        if (total <= 0)
            return true;

        var fromA = a.RemoveRatio(ratio * b.Volume / total);
        var fromB = b.RemoveRatio(ratio * a.Volume / total);
        Merge(a, fromB);
        Merge(b, fromA);
        return VgCompare(a, b);
    }

    /// <summary>
    ///     vg13 share_space(): shares with a copy of the outside's air three tiles bigger than both, so big rooms
    ///     don't empty slowly.
    /// </summary>
    private bool VgShareSpace(GasMixture air, GasMixture outside, int connections)
    {
        var sharer = new GasMixture(outside.Volume + air.Volume + 3 * Atmospherics.CellVolume)
        {
            Temperature = outside.Temperature,
        };
        VgCopyFrom(sharer, outside);
        return VgShareTiles(air, sharer, connections);
    }

    /// <summary>vg13 copy_from(): the sample's gases by volume.</summary>
    private void VgCopyFrom(GasMixture air, GasMixture sample)
    {
        var scale = sample.Volume > 0 ? air.Volume / sample.Volume : 0;
        for (var g = 0; g < air.Moles.Length; g++)
        {
            air.Moles[g] = sample.Moles[g] * scale;
        }

        air.Temperature = sample.Temperature;
    }

    /// <summary>vg13 compare(): alike enough to stop sharing (or merge).</summary>
    private bool VgCompare(GasMixture a, GasMixture b)
    {
        if (VgFailSimilarity(a.Temperature, b.Temperature, VgMinimumTemperatureDeltaToSuspend, VgMinimumTemperatureRatioToSuspend))
            return false;
        if (VgFailSimilarity(a.Pressure, b.Pressure, VgMinimumPressureDeltaToSuspend, VgMinimumPressureRatioToSuspend))
            return false;

        for (var g = 0; g < Atmospherics.TotalNumberOfGases; g++)
        {
            var densityA = a.Volume > 0 ? a.Moles[g] / a.Volume : 0;
            var densityB = b.Volume > 0 ? b.Moles[g] / b.Volume : 0;
            if (VgFailSimilarity(densityA, densityB, VgMinimumAirToSuspend, VgMinimumAirRatioToSuspend))
                return false;
        }

        return true;
    }

    private static bool VgFailSimilarity(float own, float sample, float absolute, float relative)
    {
        return MathF.Abs(own - sample) > absolute && (own < (1 - relative) * sample || own > (1 + relative) * sample);
    }

    /// <summary>
    ///     vg13 get_equalized_zone_air() and equalize_gases(): zones joined by sleeping edges are mixed evenly, so
    ///     small differences don't linger across open doors.
    /// </summary>
    private void VgEqualizeSleeping(VgZone start)
    {
        var found = new HashSet<VgZone> { start };
        var queue = new Queue<VgZone>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var zone))
        {
            foreach (var edge in zone.Edges)
            {
                if (!edge.Sleeping || edge.Kind == VgZoneEdgeKind.Outside)
                    continue;

                var other = edge.A == zone ? edge.B : edge.A;
                if (other is { Invalid: false } && found.Add(other))
                    queue.Enqueue(other);
            }
        }

        if (found.Count < 2)
            return;

        var total = new GasMixture(0f) { Temperature = start.Air.Temperature };
        foreach (var zone in found)
        {
            if (zone.Grid != start.Grid)
                VgPool(zone);
            total.Volume += zone.Air.Volume;
            Merge(total, zone.Air);
        }

        foreach (var zone in found)
        {
            VgCopyFrom(zone.Air, total);
            zone.Changed = true;
            if (zone.Grid != start.Grid)
                VgWriteBack(zone);
        }
    }

    /// <summary>
    ///     vg13 reaction_tick() on the zone's air. Reactions were written for one tile, so a tile's share reacts and the
    ///     result is scaled back up: the same as every tile of the zone reacting.
    /// </summary>
    private void VgReact(VgZone zone)
    {
        var air = zone.Air;
        if (air.Volume <= 0 || zone.Tiles.Count == 0 || air.TotalMoles <= 0)
            return;

        var sample = _vgReactSample;
        var share = Atmospherics.CellVolume / air.Volume;
        sample.Volume = Atmospherics.CellVolume;
        for (var g = 0; g < air.Moles.Length; g++)
        {
            sample.Moles[g] = air.Moles[g] * share;
        }

        sample.Temperature = air.Temperature;
        if (React(sample, zone.Tiles[0]) == ReactionResult.NoReaction)
            return;

        for (var g = 0; g < air.Moles.Length; g++)
        {
            air.Moles[g] = sample.Moles[g] / share;
        }

        air.Temperature = sample.Temperature;
        zone.Changed = true;
    }

    /// <summary>
    ///     vg13 connection_edge flow(): everything loose in a zone with a big enough difference across an edge is
    ///     knocked over or blown toward (or, on the low side, away from) the edge.
    /// </summary>
    private void VgApplyFlows()
    {
        var airflow = EntityManager.System<VgAirflowSystem>();
        var byZone = new Dictionary<VgZone, List<(VgZoneEdge Edge, float Differential)>>();
        foreach (var (zone, edge, differential) in _vgFlows)
        {
            if (!byZone.TryGetValue(zone, out var list))
                byZone[zone] = list = new();
            list.Add((edge, differential));
        }

        var query = EntityQueryEnumerator<MovedByPressureComponent, TransformComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var moved, out var xform, out var physics))
        {
            if (!moved.Enabled || xform.GridUid is not { } grid || xform.ParentUid != grid ||
                !_gridAtmosQuery.TryComp(grid, out var atmos) || !TryComp<MapGridComponent>(grid, out var gridComp))
            {
                continue;
            }

            var indices = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            if (!atmos.Tiles.TryGetValue(indices, out var tile) || tile.VgZone is not { } zone ||
                !byZone.TryGetValue(zone, out var flows))
            {
                continue;
            }

            foreach (var (edge, differential) in flows)
            {
                airflow.Flow(uid, differential, edge.ConnectingTiles, VgAirflowRange, physics);
            }
        }

        _vgFlows.Clear();
    }

    #endregion
}
