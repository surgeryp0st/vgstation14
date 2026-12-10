// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Shared._VG.Shuttles;

/// <summary>
///     vg13's <c>/obj/docking_port/destination/escape/shuttle/station</c>: where the escape shuttle docks, facing out. The
///     shuttle's own port (<see cref="Content.Shared._VG.Cargo.VgShuttlePortComponent"/>) comes to the tile in front.
/// </summary>
[RegisterComponent]
public sealed partial class VgEscapeDockComponent : Component;

/// <summary>On vg13's escape shuttle's grid while it is a grid of its own (at Central Command, or flying).</summary>
[RegisterComponent]
public sealed partial class VgEscapeShuttleComponent : Component;
