namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 /obj/machinery/computer/fluff (fluff.dm): an unusable computer for decoration. Using it only says why it
///     won't work. Not ported: the admin-ghost custom HTML pages (window_data) and their Topic() links.
/// </summary>
[RegisterComponent]
public sealed partial class VgFluffComputerComponent : Component
{
    /// <summary>vg13 deny_type: DENY_TOO_OLD rather than DENY_ACCESS_DENIED.</summary>
    [DataField]
    public bool TooOld;
}
