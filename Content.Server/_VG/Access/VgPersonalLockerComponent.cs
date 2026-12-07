// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Access;

/// <summary>
///     vg13's personal closet: owned by the first ID card swiped on it (<see cref="VgPersonalLockerSystem"/>).
/// </summary>
[RegisterComponent]
public sealed partial class VgPersonalLockerComponent : Component
{
    /// <summary>vg13 <c>registered_name</c>.</summary>
    [DataField]
    public string? RegisteredName;
}
