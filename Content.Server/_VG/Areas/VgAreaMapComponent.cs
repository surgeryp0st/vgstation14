// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Areas;

/// <summary>
///     vg13's areas on a converted map's grid: the areas the map uses and which one each tile is in. Written by
///     Tools/_VG/dmm2map from the .dmm's /area atoms and vg13's area definitions.
/// </summary>
[RegisterComponent, Access(typeof(VgAreaSystem))]
public sealed partial class VgAreaMapComponent : Component
{
    /// <summary>The vg13 turf (x, y) of the grid's tile (0, 0).</summary>
    [DataField]
    public Vector2i Origin;

    /// <summary>Tiles in a row of <see cref="Tiles"/>.</summary>
    [DataField]
    public int Width;

    /// <summary>The first is vg13's base /area (space).</summary>
    [DataField]
    public List<VgArea> Areas = new();

    /// <summary>Runs of "area index*count", row by row from the grid's tile (0, 0).</summary>
    [DataField]
    public string Tiles = string.Empty;

    /// <summary><see cref="Tiles"/> unpacked: an index into <see cref="Areas"/> for each tile.</summary>
    public ushort[]? Indices;
}

/// <summary>vg13 /area: what the port reads of one.</summary>
[DataDefinition]
public sealed partial class VgArea
{
    /// <summary>vg13 type path.</summary>
    [DataField(required: true)]
    public string Path = string.Empty;

    [DataField]
    public string Name = string.Empty;

    /// <summary>vg13 holomap_color: what the station holomap paints the area's tiles.</summary>
    [DataField]
    public Color? HolomapColor;

    /// <summary>vg13 holomap_marker: the holomap_markers.dmi state drawn at the area's middle.</summary>
    [DataField]
    public string? HolomapMarker;

    /// <summary>vg13 holomap_filter: which holomaps show the marker.</summary>
    [DataField]
    public List<VgHolomapFilter> HolomapFilters = new();

    [DataField]
    public VgHolomapDraw HolomapDraw = VgHolomapDraw.Normal;
}

/// <summary>vg13 HOLOMAP_DRAW_*.</summary>
public enum VgHolomapDraw : byte
{
    Normal,
    Full,
    Empty,
    Path,
}

/// <summary>vg13 HOLOMAP_FILTER_*, the ones areas use.</summary>
public enum VgHolomapFilter : byte
{
    Station,
    Strategic,
    Taxi,
}
