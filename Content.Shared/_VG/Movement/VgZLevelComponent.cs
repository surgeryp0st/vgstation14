// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     A whole vg13 z-level as one grid (dmm2map --zlevel): every square a tile, space being <c>VgSpace</c>, as BYOND
///     has it. Its edge is the end of the world: nothing steps or drifts off it (vg13 sends it to another z-level, which
///     isn't ported).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgZLevelComponent : Component
{
}
