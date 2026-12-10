// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Shuttles;
using Content.Shared._VG.Cargo;
using Robust.Shared.Map;

namespace Content.Server._VG.Cargo;

/// <summary>The supply shuttle docks into the station as vg13's shuttles do (<see cref="VgShuttleDockingSystem"/>).</summary>
public sealed partial class VgSupplySystem
{
    [Dependency] private VgShuttleDockingSystem _docking = default!;

    private readonly VgShuttleDock _dock = new();

    /// <summary>Whether the shuttle's tiles are part of the station now.</summary>
    public bool Docked => _dock.Docked;

    /// <summary>The shuttle's tiles on the station's grid while docked.</summary>
    public IReadOnlyCollection<Vector2i> DockedTiles => _dock.Tiles.Keys;

    private void MoveIntoDock(EntityUid shuttle, EntityUid dock, out bool moved)
    {
        moved = _docking.MoveToDock(_dock, shuttle, dock);
        if (moved)
            Shuttle = _dock.Station;
    }

    private EntityUid? Undock(EntityUid map)
    {
        if (_docking.Undock(_dock, map) is not { } shuttle)
            return null;
        _meta.SetEntityName(shuttle, "supply shuttle");
        EnsureComp<VgSupplyShuttleComponent>(shuttle);
        Shuttle = shuttle;
        return shuttle;
    }

    private bool OnShuttle(EntityUid grid, EntityUid uid) => _docking.OnShuttle(_dock, grid, uid);

    private bool Aboard(EntityUid shuttle, EntityUid uid) => _docking.Aboard(_dock, shuttle, uid);

    private void ResetDocking() => _dock.Reset();
}
