namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13 rechargeable = FALSE: an energy gun that doesn't go in a recharger.
/// </summary>
[RegisterComponent]
public sealed partial class VgNoRechargeComponent : Component
{
    /// <summary>
    ///     vg13 non_rechargeable_reason, told to whoever tries.
    /// </summary>
    [DataField]
    public LocId Reason = "vg-gun-no-recharge-port";
}
