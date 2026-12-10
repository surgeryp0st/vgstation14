// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;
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

/// <summary>On one of vg13's escape pods' grids once it has left the station with the emergency shuttle.</summary>
[RegisterComponent]
public sealed partial class VgEscapePodComponent : Component;

/// <summary>vg13's <c>/obj/machinery/podcomputer</c>: shows when the emergency shuttle is on its way.</summary>
[RegisterComponent]
public sealed partial class VgPodComputerComponent : Component;

[Serializable, NetSerializable]
public enum VgPodComputerVisuals : byte
{
    ShuttleOnline,
}

[Serializable, NetSerializable]
public enum VgPodComputerVisualLayers : byte
{
    Base,
}
