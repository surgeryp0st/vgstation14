using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13's gatling laser and gatling gun (minigun.dm Fire()): one pull of the trigger is a burst, the shots after
///     the first going at random tiles around the target while the charge or the belt lasts.
/// </summary>
[RegisterComponent]
public sealed partial class VgBurstFireComponent : Component
{
    /// <summary>
    ///     vg13 beams_per_burst, the first included.
    /// </summary>
    [DataField]
    public int Shots = 10;

    /// <summary>
    ///     vg13 sleep(0.5) between beams.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(0.05);

    /// <summary>
    ///     vg13 orange(target, 1): how far from the target the other beams land, in tiles.
    /// </summary>
    [DataField]
    public int Scatter = 1;

    /// <summary>
    ///     vg13 end_sound: played when the burst is over.
    /// </summary>
    [DataField]
    public SoundSpecifier? EndSound;

    /// <summary>
    ///     vg13 New(): half of the gatling lasers sound different. The other fire sound, and the end sound with it.
    /// </summary>
    [DataField]
    public SoundSpecifier? AltGunshot;

    [DataField]
    public SoundSpecifier? AltEndSound;

    /// <summary>
    ///     vg13's gatling gun (process_chambered()): every round fired leaves one of these at the gun's feet, thrown
    ///     off to the side of its holder.
    /// </summary>
    [DataField]
    public EntProtoId? Casing;

    public int Remaining;
    public TimeSpan Next;
    public EntityUid User;
    public EntityCoordinates Target;
}

/// <summary>
///     On a gun in the middle of a burst.
/// </summary>
[RegisterComponent]
public sealed partial class VgActiveBurstComponent : Component;
