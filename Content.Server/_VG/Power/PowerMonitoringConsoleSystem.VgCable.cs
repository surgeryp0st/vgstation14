// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Power;
using Content.Shared.Power;
using Robust.Shared.Map.Components;

namespace Content.Server.Power.EntitySystems;

// The power monitor's map of vg13 cables: where their ends point, not which tiles have one.
internal sealed partial class PowerMonitoringConsoleSystem
{
    /// <summary>
    ///     A vg13 cable on the map of every cable: its tile's ends are worked out again from the cables on it now
    ///     (leaving out one being taken up). False for SS14's cables, which keep their tile bit.
    /// </summary>
    private bool VgCableTile(EntityUid cable, EntityUid gridUid, MapGridComponent grid, Vector2i tile, PowerCableChunk chunk, bool removed = false)
    {
        if (!HasComp<VgCableComponent>(cable))
            return false;

        byte ends = 0;
        foreach (var other in _sharedMapSystem.GetAnchoredEntities(gridUid, grid, tile))
        {
            if ((!removed || other != cable) && TryComp<VgCableComponent>(other, out var there))
                ends |= VgCableEnds.Bits(there);
        }
        if (!removed && TryComp<VgCableComponent>(cable, out var own))
            ends |= VgCableEnds.Bits(own);

        chunk.VgEnds[VgCableEnds.Index(SharedMapSystem.GetChunkRelative(tile, ChunkSize))] = ends;
        return true;
    }

    /// <summary>A vg13 cable on the map of the network in focus.</summary>
    private bool VgCableFocus(EntityUid cable, Vector2i relative, PowerCableChunk chunk)
    {
        if (!TryComp<VgCableComponent>(cable, out var comp))
            return false;
        chunk.VgEnds[VgCableEnds.Index(relative)] |= VgCableEnds.Bits(comp);
        return true;
    }
}
