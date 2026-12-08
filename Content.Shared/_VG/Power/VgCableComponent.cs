// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Power;

/// <summary>
///     vg13's power cable (cable.dm): a wire between two ends of its turf, d1 and d2 as BYOND dirs (0 is the knot in
///     the middle, where machines on the turf connect). It joins the wires its ends meet, not every wire next to it,
///     so wires can cross and run side by side. The icon is "d1-d2" with the cable's colour.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgCableComponent : Component
{
    [DataField, AutoNetworkedField]
    public int D1;

    [DataField, AutoNetworkedField]
    public int D2 = 1;

    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#FF0000");

    /// <summary>vg13 cable/heavyduty: too tough for wirecutters, and only heavy coil joins it.</summary>
    [DataField]
    public bool Heavy;
}
