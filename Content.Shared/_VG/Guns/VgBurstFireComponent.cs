using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13's gatling laser (guns/energy/minigun.dm Fire()): one pull of the trigger is a burst, the beams after the
///     first going at random tiles around the target while the charge lasts.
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
