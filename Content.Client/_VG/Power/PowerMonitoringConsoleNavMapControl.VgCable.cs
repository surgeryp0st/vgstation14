// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Shared._VG.Power;
using Content.Shared.Power;
using static Content.Shared.Power.SharedPowerMonitoringConsoleSystem;

namespace Content.Client.Power;

// vg13 cables on the power monitor's map: a line from the middle of the tile to each edge or corner an end points at.
public sealed partial class PowerMonitoringConsoleNavMapControl
{
    private void VgCableLines(Dictionary<Vector2i, PowerCableChunk> chunks, Vector2 gridOffset, List<PowerMonitoringConsoleLine> lines)
    {
        if (_grid == null)
            return;

        foreach (var chunk in chunks.Values)
        {
            if (chunk.VgEnds == null)
                continue;

            for (var index = 0; index < chunk.VgEnds.Length; index++)
            {
                var ends = chunk.VgEnds[index];
                if (ends == 0)
                    continue;

                // As SS14's lines are: the tile's corner, the map's Y downwards, then to the middle of the tile.
                var tile = (chunk.Origin * ChunkSize + GetTileFromIndex(index)) * _grid.TileSize;
                var centre = new Vector2(tile.X, -tile.Y) + gridOffset;
                for (var bit = 0; bit < VgCableEnds.Dirs.Length; bit++)
                {
                    if ((ends & (1 << bit)) == 0)
                        continue;
                    var way = VgCableEnds.Vector(VgCableEnds.Dirs[bit]);
                    var end = centre + new Vector2(way.X, -way.Y) * (_grid.TileSize * 0.5f);
                    lines.Add(new PowerMonitoringConsoleLine(centre, end, PowerMonitoringConsoleLineGroup.HighVoltage));
                }
            }
        }
    }
}
