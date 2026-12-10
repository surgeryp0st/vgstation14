// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.Server._VG.Areas;
using Content.Shared.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Cargo;
using Content.Shared.Atmos;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Cargo;

/// <summary>
///     vg13 moves a shuttle's turfs into the station when it docks (<c>move_area_to()</c>), so the docked supply shuttle
///     is part of the station: its air meets the station's at the door, and things are walked, pulled and pushed on and
///     off it like anywhere else. Here the shuttle's grid is merged into the station's grid at the dock, and on
///     leaving its tiles and everything on them are lifted back onto a grid of their own at Central Command.
/// </summary>
public sealed partial class VgSupplySystem
{
    [Dependency] private GridFixtureSystem _gridFixture = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private VgAreaSystem _areas = default!;

    /// <summary>While docked: the station's grid, which holds the shuttle's tiles.</summary>
    private EntityUid? _dockedGrid;

    /// <summary>While docked: each shuttle tile on the station's grid, and where it is on the shuttle's own grid.</summary>
    private readonly Dictionary<Vector2i, Vector2i> _docked = new();

    /// <summary>While docked: shuttle grid to station grid.</summary>
    private Matrix3x2 _dockMatrix = Matrix3x2.Identity;

    private Angle _dockRotation;

    /// <summary>The shuttle's areas (dmm2map), kept while its tiles are the station's.</summary>
    private (Vector2i Origin, int Width, List<VgArea> Areas, string Tiles)? _shuttleAreas;

    /// <summary>Whether the shuttle's tiles are part of the station now.</summary>
    public bool Docked => _dockedGrid != null;

    /// <summary>The shuttle's tiles on the station's grid while docked.</summary>
    public IReadOnlyCollection<Vector2i> DockedTiles => _docked.Keys;

    /// <summary>Merges the shuttle into <paramref name="station"/>, the shuttle's grid placed at this world position.</summary>
    private void MergeInto(EntityUid shuttle, EntityUid station, Vector2 gridPos, Angle gridRot)
    {
        var shuttleGrid = Comp<MapGridComponent>(shuttle);
        var stationGrid = Comp<MapGridComponent>(station);
        var stationXform = Transform(station);

        // The engine merges grids on one map: the shuttle comes to the dock first.
        if (stationXform.MapUid is { } stationMap)
        {
            _transform.SetCoordinates(shuttle, new EntityCoordinates(stationMap, gridPos));
            _transform.SetLocalRotation(shuttle, gridRot);
        }

        _dockMatrix = Matrix3Helpers.CreateTransform(gridPos, gridRot) * _transform.GetInvWorldMatrix(stationXform);
        _dockRotation = (gridRot - _transform.GetWorldRotation(stationXform)).Reduced();
        _docked.Clear();

        var air = new List<(Vector2i Tile, GasMixture Air)>();
        foreach (var tile in _map.GetAllTiles(shuttle, shuttleGrid))
        {
            var to = Vector2.Transform(tile.GridIndices + stationGrid.TileSizeHalfVector, _dockMatrix).Floored();
            _docked[to] = tile.GridIndices;
            if (_atmosphere.GetTileMixture(shuttle, null, tile.GridIndices) is { } mixture)
                air.Add((to, mixture.Clone()));
        }

        _shuttleAreas = TryComp<VgAreaMapComponent>(shuttle, out var areas)
            ? (areas.Origin, areas.Width, areas.Areas, areas.Tiles)
            : null;

        // The tiles go first so loose things land on them; the engine moves what is anchored with its tile.
        var tiles = new List<(Vector2i, Tile)>();
        foreach (var tile in _map.GetAllTiles(shuttle, shuttleGrid))
        {
            tiles.Add((_docked.First(d => d.Value == tile.GridIndices).Key, tile.Tile));
        }
        _map.SetTiles(station, stationGrid, tiles);

        var loose = new List<EntityUid>();
        var children = Transform(shuttle).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!Transform(child).Anchored)
                loose.Add(child);
        }

        foreach (var uid in loose)
        {
            var xform = Transform(uid);
            var rotation = xform.LocalRotation + _dockRotation;
            _transform.SetCoordinates(uid, xform, new EntityCoordinates(station, Vector2.Transform(xform.LocalPosition, _dockMatrix)), rotation);
        }

        _gridFixture.Merge(station, shuttle, _dockMatrix, stationGrid, shuttleGrid);

        foreach (var (tile, mixture) in air)
        {
            _atmosphere.VgSeedTileAir(station, tile, mixture);
        }

        _dockedGrid = station;
        Shuttle = station;
    }

    /// <summary>Lifts the shuttle's tiles and what is on them off the station onto a new grid on <paramref name="map"/>.</summary>
    private EntityUid? Undock(EntityUid map)
    {
        if (_dockedGrid is not { } station || !TryComp<MapGridComponent>(station, out var stationGrid))
            return null;

        var created = _map.CreateGridEntity(map);
        var shuttle = created.Owner;
        var shuttleGrid = created.Comp;
        _meta.SetEntityName(shuttle, "supply shuttle");
        EnsureComp<GridAtmosphereComponent>(shuttle);
        EnsureComp<VgSupplyShuttleComponent>(shuttle);
        if (_shuttleAreas is { } kept)
        {
            _areas.SetAreas(shuttle, kept.Origin, kept.Width, kept.Areas, kept.Tiles);
        }

        Matrix3x2.Invert(_dockMatrix, out var back);
        var tiles = new List<(Vector2i, Tile)>();
        var air = new List<(Vector2i Tile, GasMixture Air)>();
        foreach (var (at, own) in _docked)
        {
            if (!_map.TryGetTileRef(station, stationGrid, at, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;
            tiles.Add((own, tileRef.Tile));
            if (_atmosphere.GetTileMixture(station, null, at) is { } mixture)
                air.Add((own, mixture.Clone()));
        }

        _map.SetTiles(shuttle, shuttleGrid, tiles);

        // Everything standing or fixed on the shuttle's tiles goes with them.
        var moving = new List<EntityUid>();
        var children = Transform(station).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (_docked.ContainsKey(_map.TileIndicesFor(station, stationGrid, Transform(child).Coordinates)))
                moving.Add(child);
        }

        foreach (var uid in moving)
        {
            var xform = Transform(uid);
            var anchored = xform.Anchored;
            var rotation = xform.LocalRotation - _dockRotation;
            if (anchored)
            {
                var own = _docked[_map.TileIndicesFor(station, stationGrid, xform.Coordinates)];
                _transform.Unanchor(uid, xform, setPhysics: false);
                _transform.AnchorEntity((uid, xform, MetaData(uid)), (shuttle, shuttleGrid), own);
            }
            else
            {
                _transform.SetCoordinates(uid, xform, new EntityCoordinates(shuttle, Vector2.Transform(xform.LocalPosition, back)));
            }

            _transform.SetLocalRotation(uid, rotation, xform);
        }

        var clear = new List<(Vector2i, Tile)>();
        foreach (var at in _docked.Keys)
        {
            clear.Add((at, Tile.Empty));
        }
        _map.SetTiles(station, stationGrid, clear);

        foreach (var (tile, mixture) in air)
        {
            _atmosphere.VgSeedTileAir(shuttle, tile, mixture);
        }

        _docked.Clear();
        _dockedGrid = null;
        Shuttle = shuttle;
        return shuttle;
    }

    /// <summary>Whether this thing on <paramref name="grid"/> is on the shuttle.</summary>
    private bool OnShuttle(EntityUid grid, EntityUid uid)
    {
        if (_dockedGrid != grid)
            return Transform(uid).ParentUid == grid;

        var xform = Transform(uid);
        return xform.ParentUid == grid && TryComp<MapGridComponent>(grid, out var gridComp)
            && _docked.ContainsKey(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
    }

    /// <summary>Whether this thing, wherever it is held, is on the shuttle.</summary>
    private bool Aboard(EntityUid shuttle, EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid != shuttle)
            return false;
        if (_dockedGrid != shuttle || !TryComp<MapGridComponent>(shuttle, out var grid))
            return true;
        return _docked.ContainsKey(_map.TileIndicesFor(shuttle, grid, _transform.GetMoverCoordinates(uid)));
    }

    private void ResetDocking()
    {
        _docked.Clear();
        _dockedGrid = null;
        _shuttleAreas = null;
    }
}
