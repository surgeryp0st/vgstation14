using Robust.Shared.Audio;

namespace Content.Server._VG.Preferences;

/// <summary>
///     vg13's asthma inhaler (inhaler.dm): puffs 5 units of albuterol straight into the blood, and never runs out.
/// </summary>
[RegisterComponent]
public sealed partial class VgInhalerComponent : Component
{
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VG/Items/spray2.ogg");

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(0.8);

    [DataField]
    public TimeSpan NextPuff;
}
