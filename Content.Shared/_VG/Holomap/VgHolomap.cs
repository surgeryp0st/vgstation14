// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Holomap;

/// <summary>
///     vg13's station holomap (code/modules/html_interface/map/station_map.dm): a 480x480 picture of the station, a
///     pixel a turf, drawn over the game view. The server makes it from the grid; these are the numbers both sides use.
/// </summary>
public static class VgHolomap
{
    /// <summary>vg13 icons/480x480.dmi: (2 * world.view + 1) * WORLD_ICON_SIZE.</summary>
    public const int Size = 480;

    /// <summary>vg13 extraMiniMaps HOLOMAP_EXTRA_STATIONMAPSMALL: the map on a station map's screen.</summary>
    public const int SmallSize = 32;
}

/// <summary>
///     On a grid with a holomap: vg13's small_map, the whole map scaled to 32x32 for the screens of the grid's wall
///     station maps (RGBA, top row first).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgHolomapGridComponent : Component
{
    [DataField, AutoNetworkedField]
    public byte[] Small = Array.Empty<byte>();
}

/// <summary>
///     vg13 /obj/machinery/station_map: stand on its tile facing it and use it, and the holomap comes up for as long
///     as you stay there. One watcher at a time.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgStationMapComponent : Component
{
    /// <summary>vg13 watching_mob.</summary>
    public EntityUid? Watcher;

    /// <summary>
    ///     vg13 /obj/machinery/station_map/strategic: a table anyone next to it can watch, as many at once, with no
    ///     "you are here".
    /// </summary>
    [DataField]
    public bool Strategic;
}

/// <summary>A holomap_markers.dmi icon on the map, its bottom left corner at this pixel from the map's bottom left.</summary>
[Serializable, NetSerializable]
public record struct VgHolomapMarker(string State, int X, int Y);

/// <summary>Server to client: put the holomap up.</summary>
[Serializable, NetSerializable]
public sealed class VgHolomapShowEvent : EntityEventArgs
{
    /// <summary>Which picture; one the client was sent before comes without <see cref="Pixels"/>.</summary>
    public int Id;

    /// <summary>Runs of (palette index, count low, count high) over the picture's pixels, top row first.</summary>
    public byte[]? Pixels;

    public Color[]? Palette;

    public VgHolomapMarker[]? Markers;

    /// <summary>The vg13 turf of "you are here", or null for no cursor.</summary>
    public Vector2i? Cursor;

    /// <summary>vg13 workplace_markers for the watcher's job (turfs); empty for no Find Workplace button.</summary>
    public Vector2i[] Workplaces = Array.Empty<Vector2i>();

    /// <summary>vg13 bogus: this place has no map, and the picture says so.</summary>
    public bool Bogus;
}

/// <summary>Server to client: "you are here" moved.</summary>
[Serializable, NetSerializable]
public sealed class VgHolomapCursorEvent : EntityEventArgs
{
    public Vector2i Cursor;
}

/// <summary>Server to client: take the holomap down.</summary>
[Serializable, NetSerializable]
public sealed class VgHolomapHideEvent : EntityEventArgs;

public enum VgStationMapLayers : byte
{
    /// <summary>vg13 small_station_map.</summary>
    Small,
}
