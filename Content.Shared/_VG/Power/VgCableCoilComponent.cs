// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Shared._VG.Power;

/// <summary>
///     vg13's cable coil (stacks/cable.dm): lays vg13 cable (<see cref="VgCableComponent"/>) a piece at a time, on
///     bare plating or onto a cable already there.
/// </summary>
[RegisterComponent]
public sealed partial class VgCableCoilComponent : Component
{
    /// <summary>The cable it lays.</summary>
    [DataField]
    public string Cable = "VgCable";
}
