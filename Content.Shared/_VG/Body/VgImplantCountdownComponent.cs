namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 implant_removal fail_step(): something beeps inside, and <c>spawn(25) imp.activate()</c>. On an implant;
///     the server sets it off (its action, as if its owner used it) when the time comes.
/// </summary>
[RegisterComponent]
public sealed partial class VgImplantCountdownComponent : Component
{
    [DataField]
    public TimeSpan At;

    /// <summary>
    ///     vg13 explosive implant small_boom() rather than activate().
    /// </summary>
    [DataField]
    public bool SmallBoom;
}
