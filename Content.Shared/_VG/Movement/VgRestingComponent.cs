// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>vg13 resting: the mob chose to lie down (lay_down(), the rest button) and stays down until it chooses to
/// get up. See <see cref="VgRestSystem"/>.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgRestingComponent : Component;
