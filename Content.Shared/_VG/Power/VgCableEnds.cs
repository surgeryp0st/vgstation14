// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Power;

namespace Content.Shared._VG.Power;

/// <summary>
///     The power monitor's map of vg13 cables (<see cref="PowerCableChunk.VgEnds"/>): a bit for each of the eight ways
///     a cable end can point from its tile. A cable's 0 end, the knot in the middle, needs none.
/// </summary>
public static class VgCableEnds
{
    /// <summary>BYOND directions, in bit order.</summary>
    public static readonly int[] Dirs = [1, 2, 4, 8, 5, 6, 9, 10];

    public static byte Bit(int dir)
    {
        var index = Array.IndexOf(Dirs, dir);
        return index < 0 ? (byte) 0 : (byte) (1 << index);
    }

    public static byte Bits(VgCableComponent cable)
    {
        return (byte) (Bit(cable.D1) | Bit(cable.D2));
    }

    public static int Index(Vector2i relativeTile)
    {
        return relativeTile.X * SharedPowerMonitoringConsoleSystem.ChunkSize + relativeTile.Y;
    }

    /// <summary>Which way a BYOND direction goes on the grid (north is +Y).</summary>
    public static Vector2i Vector(int dir)
    {
        return new Vector2i((dir & 4) != 0 ? 1 : (dir & 8) != 0 ? -1 : 0, (dir & 1) != 0 ? 1 : (dir & 2) != 0 ? -1 : 0);
    }
}
