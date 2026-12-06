using Robust.Shared.GameStates;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 organ_external implants: an implant or a bit of shrapnel inside one limb of a body. Implants stay in SS14's
///     implant container (so they keep working); shrapnel is held in the body's <c>vg-embedded-</c> containers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgInLimbComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Limb = VgLimbs.Head;

    /// <summary>
    ///     When it went in: vg13's implants list is in that order.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Since;
}
