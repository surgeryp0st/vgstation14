// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Jobs;

/// <summary>
///     The alternative title somebody spawned under (vg13 <c>mind.role_alt_title</c>), by its name.
/// </summary>
[RegisterComponent]
public sealed partial class VgJobTitleComponent : Component
{
    [DataField]
    public string Title = string.Empty;
}
