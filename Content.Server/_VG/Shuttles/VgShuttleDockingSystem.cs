// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using System.Numerics;
using Content.Server._VG.Areas;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Cargo;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Server.GameObjects;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Shuttles;

/// <summary>
///     A shuttle that docks as vg13's do: where it is while its tiles are the station's.
/// </summary>
public sealed class VgShuttleDock
{
    /// <summary>While docked: the station's grid, which holds the shuttle's tiles.</summary>
    public EntityUid? Station;

    /// <summary>While docked: each shuttle tile on the station's grid, and where it is on the shuttle's own grid.</summary>
    public readonly Dictionary<Vector2i, Vector2i> Tiles = new();

    /// <summary>While docked: shuttle grid to station grid.</summary>
    public Matrix3x2 Matrix = Matrix3x2.Identity;

    /// <summary>While docked: the shuttle grid's world position and rotation at the dock.</summary>
    public Vector2 WorldPosition;
    public Angle WorldRotation;

    public Angle Rotation;

    /// <summary>The shuttle's areas (dmm2map), kept while its tiles are the station's.</summary>
    public (Vector2i Origin, int Width, List<VgArea> Areas, string Tiles)? Areas;

    public bool Docked => Station != null;

    public void Reset()
    {
        Tiles.Clear();
        Station = null;
        Areas = null;
    }
}

/// <summary>
///     vg13 moves a shuttle's turfs into the station when it docks (<c>move_area_to()</c>), so a docked shuttle is part
///     of the station: its air meets the station's at the door, and things are walked, pulled and pushed on and off it
///     like anywhere else. Here the shuttle's grid is merged into the station's grid at the dock, and on leaving its
///     tiles and everything on them are lifted back onto a grid of their own.
/// </summary>
public sealed class VgShuttleDockingSystem : EntitySystem
{
    [Dependency] private GridFixtureSystem _gridFixture = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>The shuttle's docking port (<c>/obj/docking_port/shuttle</c>), if it has one.</summary>
    public EntityUid? Port(EntityUid shuttle)
    {
        var query = EntityQueryEnumerator<VgShuttlePortComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == shuttle)
                return uid;
        }

        return null;
    }

    /// <summary>
    ///     Puts the shuttle's docking port on the tile in front of <paramref name="dock"/>, facing it (vg13's
    ///     <c>move_to_dock</c>), and merges the shuttle into the dock's grid.
    /// </summary>
    public bool MoveToDock(VgShuttleDock state, EntityUid shuttle, EntityUid dock)
    {
        if (Port(shuttle) is not { } port)
            return false;

        var dockXform = Transform(dock);
        if (dockXform.MapUid == null)
            return false;

        var (dockPos, dockRot) = _transform.GetWorldPositionRotation(dockXform);
        var portXform = Transform(port);
        var portRot = portXform.LocalRotation;
        var portPos = portXform.LocalPosition;

        // The port faces the dock: its world facing is the dock's turned around.
        var gridRot = dockRot + Math.PI - portRot;
        var facing = dockRot.GetCardinalDir().ToVec();
        var target = dockPos + facing;
        var gridPos = target - gridRot.RotateVec(portPos);

        // vg13 moves the turfs into the station: the shuttle becomes part of the dock's grid.
        if (dockXform.GridUid is not { } station || station == shuttle)
            return false;
        MergeInto(state, shuttle, station, gridPos, gridRot.Reduced());
        return true;
    }

    /// <summary>Merges the shuttle into <paramref name="station"/>, the shuttle's grid placed at this world position.</summary>
    public void MergeInto(VgShuttleDock state, EntityUid shuttle, EntityUid station, Vector2 gridPos, Angle gridRot)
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

        state.Matrix = Matrix3Helpers.CreateTransform(gridPos, gridRot) * _transform.GetInvWorldMatrix(stationXform);
        state.Rotation = (gridRot - _transform.GetWorldRotation(stationXform)).Reduced();
        state.WorldPosition = gridPos;
        state.WorldRotation = gridRot;
        state.Tiles.Clear();

        var air = new List<(Vector2i Tile, GasMixture Air)>();
        var own = new Dictionary<Vector2i, Vector2i>();
        foreach (var tile in _map.GetAllTiles(shuttle, shuttleGrid))
        {
            var to = Vector2.Transform(tile.GridIndices + stationGrid.TileSizeHalfVector, state.Matrix).Floored();
            state.Tiles[to] = tile.GridIndices;
            own[tile.GridIndices] = to;
            if (_atmosphere.GetTileMixture(shuttle, null, tile.GridIndices) is { } mixture)
                air.Add((to, mixture.Clone()));
        }

        state.Areas = TryComp<VgAreaMapComponent>(shuttle, out var areas)
            ? (areas.Origin, areas.Width, areas.Areas, areas.Tiles)
            : null;

        // The tiles go first so loose things land on them; the engine moves what is anchored with its tile.
        var tiles = new List<(Vector2i, Tile)>();
        foreach (var tile in _map.GetAllTiles(shuttle, shuttleGrid))
        {
            tiles.Add((own[tile.GridIndices], tile.Tile));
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
            var rotation = xform.LocalRotation + state.Rotation;
            _transform.SetCoordinates(uid, xform, new EntityCoordinates(station, Vector2.Transform(xform.LocalPosition, state.Matrix)), rotation);
        }

        _gridFixture.Merge(station, shuttle, state.Matrix, stationGrid, shuttleGrid);

        foreach (var (tile, mixture) in air)
        {
            _atmosphere.VgSeedTileAir(station, tile, mixture);
        }

        state.Station = station;
    }

    /// <summary>
    ///     Lifts the shuttle's tiles and what is on them off the station onto a new grid on <paramref name="map"/>, at
    ///     the map's origin, or with <paramref name="inPlace"/> where it stood docked. Not on the station's own map when
    ///     that is a z-level: the new grid would lie over the z-level's space tiles, and the engine's grid traversal
    ///     can move whoever is aboard onto either grid.
    /// </summary>
    public EntityUid? Undock(VgShuttleDock state, EntityUid map, bool inPlace = false)
    {
        if (state.Station is not { } station || !TryComp<MapGridComponent>(station, out var stationGrid))
            return null;

        var created = _map.CreateGridEntity(map);
        var shuttle = created.Owner;
        var shuttleGrid = created.Comp;
        if (inPlace)
        {
            _transform.SetWorldPositionRotation(shuttle, state.WorldPosition, state.WorldRotation);
        }

        EnsureComp<GridAtmosphereComponent>(shuttle);
        if (state.Areas is { } kept)
        {
            _areas.SetAreas(shuttle, kept.Origin, kept.Width, kept.Areas, kept.Tiles);
        }

        Matrix3x2.Invert(state.Matrix, out var back);
        var tiles = new List<(Vector2i, Tile)>();
        var air = new List<(Vector2i Tile, GasMixture Air)>();
        foreach (var (at, own) in state.Tiles)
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
            if (state.Tiles.ContainsKey(_map.TileIndicesFor(station, stationGrid, Transform(child).Coordinates)))
                moving.Add(child);
        }

        foreach (var uid in moving)
        {
            var xform = Transform(uid);
            var anchored = xform.Anchored;
            var rotation = xform.LocalRotation - state.Rotation;
            if (anchored)
            {
                var own = state.Tiles[_map.TileIndicesFor(station, stationGrid, xform.Coordinates)];
                _transform.Unanchor(uid, xform, setPhysics: false);
                _transform.AnchorEntity((uid, xform, MetaData(uid)), (shuttle, shuttleGrid), own);
            }
            else
            {
                _transform.SetCoordinates(uid, xform, new EntityCoordinates(shuttle, Vector2.Transform(xform.LocalPosition, back)));
            }

            _transform.SetLocalRotation(uid, rotation, xform);
        }

        // What was under the shuttle comes back: on a z-level that is space (VgZLevelSystem).
        var clear = new List<(Vector2i, Tile)>();
        foreach (var at in state.Tiles.Keys)
        {
            clear.Add((at, Tile.Empty));
        }
        _map.SetTiles(station, stationGrid, clear);

        foreach (var (tile, mixture) in air)
        {
            _atmosphere.VgSeedTileAir(shuttle, tile, mixture);
        }

        state.Tiles.Clear();
        state.Station = null;
        return shuttle;
    }

    /// <summary>Whether this thing on <paramref name="grid"/> (a child of it) is on the shuttle.</summary>
    public bool OnShuttle(VgShuttleDock state, EntityUid grid, EntityUid uid)
    {
        if (state.Station != grid)
            return Transform(uid).ParentUid == grid;

        var xform = Transform(uid);
        return xform.ParentUid == grid && TryComp<MapGridComponent>(grid, out var gridComp)
            && state.Tiles.ContainsKey(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
    }

    /// <summary>Whether this thing, wherever it is held, is on the shuttle.</summary>
    public bool Aboard(VgShuttleDock state, EntityUid shuttle, EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid != shuttle)
            return false;
        if (state.Station != shuttle || !TryComp<MapGridComponent>(shuttle, out var grid))
            return true;
        return state.Tiles.ContainsKey(_map.TileIndicesFor(shuttle, grid, _transform.GetMoverCoordinates(uid)));
    }
}
