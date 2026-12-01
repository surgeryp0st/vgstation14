using Robust.Shared.GameObjects;

namespace Content.Shared._VG.Chat;

/// <summary>
///     A fixed job for this speaker in vg13's radio line, like the Arrivals Announcement Computer's
///     "Automated Announcement".
/// </summary>
[RegisterComponent]
public sealed partial class VgRadioJobComponent : Component
{
    [DataField(required: true)]
    public LocId Job;
}
