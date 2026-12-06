namespace Content.Shared._VG.Clothing;

/// <summary>
///     vg13 /obj/item/clothing/glasses/welding: using them flips them up out of your face or down over your eyes; up,
///     they don't protect them.
/// </summary>
[RegisterComponent]
public sealed partial class VgWeldingGogglesComponent : Component
{
    /// <summary>The goggles' eye protection while down.</summary>
    [DataField]
    public TimeSpan ProtectionTime = TimeSpan.FromSeconds(10);
}
