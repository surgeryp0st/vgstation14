// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Access;

/// <summary>
///     vg13's Identification Computer (<see cref="VgIdComputerSystem"/>), on an SS14 ID card console whose two card
///     slots it uses.
/// </summary>
[RegisterComponent]
public sealed partial class VgIdComputerComponent : Component
{
    /// <summary>vg13 <c>mode</c>: showing the crew manifest instead of the card.</summary>
    [DataField]
    public bool Manifest;

    /// <summary>vg13 <c>printing</c>: when the paper comes out.</summary>
    [DataField]
    public TimeSpan? PrintingUntil;
}
