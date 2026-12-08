// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Power;

/// <summary>
///     vg13's cable coil (stacks/cable.dm): lays vg13 cable (<see cref="VgCableComponent"/>) a piece at a time, on
///     bare plating or onto a cable already there. The cable takes the coil's colour.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgCableCoilComponent : Component
{
    /// <summary>The cable it lays.</summary>
    [DataField]
    public string Cable = "VgCable";

    /// <summary>vg13's color var: the coil's and its cable's.</summary>
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#FF0000");

    /// <summary>Whether the coil's own sprite is drawn in the colour (SS14's coils have theirs painted in).</summary>
    [DataField]
    public bool Tint = true;

    /// <summary>vg13 cable_coil/heavyduty: the coil that joins heavy cable.</summary>
    [DataField]
    public bool Heavy;

    /// <summary>vg13 cable_coil/random: one of these is picked when the coil is made.</summary>
    [DataField]
    public List<Color>? RandomColors;
}
