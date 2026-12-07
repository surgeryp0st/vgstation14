// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Holomap;

/// <summary>On a mob with a holomap up: what shows it (a wall station map, or a PDA with the map application).</summary>
[RegisterComponent, Access(typeof(VgHolomapSystem))]
public sealed partial class VgHolomapWatcherComponent : Component
{
    public EntityUid Source;

    /// <summary>A portable map follows its holder: the turf the cursor was last sent for.</summary>
    public Vector2i? Cursor;

    public EntityUid? Grid;
}
