namespace Content.Shared._VG.Preferences;

/// <summary>
///     The handicaps picked in character setup that need watching during the round. Server only.
/// </summary>
[RegisterComponent]
public sealed partial class VgHandicapsComponent : Component
{
    [DataField]
    public VgDisability Disabilities;

    public bool Has(VgDisability disability)
    {
        return (Disabilities & disability) != 0;
    }
}
