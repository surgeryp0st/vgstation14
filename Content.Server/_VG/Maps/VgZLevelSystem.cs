// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Movement;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Maps;

/// <summary>
///     A whole vg13 z-level as one grid (<see cref="VgZLevelComponent"/>): every square stays a tile. Where SS14 would
///     leave no tile (a lattice cut away, a floor blown out to its base turf, which is nothing), the square becomes
///     space (<c>VgSpace</c>), as a BYOND turf becomes /turf/space; the grid never gets a hole off it.
/// </summary>
public sealed class VgZLevelSystem : EntitySystem
{
    [Dependency] private ITileDefinitionManager _tileDefs = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private readonly List<(Vector2i, Tile)> _refill = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgZLevelComponent, TileChangedEvent>(OnTileChanged);
    }

    private void OnTileChanged(Entity<VgZLevelComponent> ent, ref TileChangedEvent args)
    {
        _refill.Clear();
        foreach (var change in args.Changes)
        {
            if (change.NewTile.IsEmpty)
                _refill.Add((change.GridIndices, new Tile(_tileDefs["VgSpace"].TileId)));
        }

        if (_refill.Count == 0 || !TryComp<MapGridComponent>(ent, out var grid))
            return;

        _map.SetTiles(ent.Owner, grid, _refill);
    }
}
