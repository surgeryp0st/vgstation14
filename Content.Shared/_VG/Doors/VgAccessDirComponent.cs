// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Doors;

/// <summary>
///     vg13 <c>req_access_dir</c> and <c>access_not_dir</c>: a door that only checks access for somebody standing on
///     one side of it (Medbay's front doors: anyone inside can leave).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgAccessDirComponent : Component
{
    /// <summary>The sides, as seen from the door, where access is checked.</summary>
    [DataField, AutoNetworkedField]
    public DirectionFlag Dir;

    /// <summary>vg13 <c>access_not_dir</c>: whether somebody on any other side gets through.</summary>
    [DataField, AutoNetworkedField]
    public bool NotDir = true;
}
