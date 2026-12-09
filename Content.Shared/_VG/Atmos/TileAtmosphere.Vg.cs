using Content.Shared._VG.Atmos;

namespace Content.Shared.Atmos;

public sealed partial class TileAtmosphere
{
    /// <summary>The vg13 ZAS zone this tile is in, if any.</summary>
    [ViewVariables]
    public VgZone? VgZone;

    /// <summary>A door stands on the tile: zones don't cross it (vg13 ZONE_BLOCKED).</summary>
    [ViewVariables]
    public bool VgDoor;

    /// <summary>The directions air could leave the tile when its zone was last worked out.</summary>
    [ViewVariables]
    public AtmosDirection VgOpenDirections;
}
