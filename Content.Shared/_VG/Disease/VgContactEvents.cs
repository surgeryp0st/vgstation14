using Content.Shared._VG.Body;

namespace Content.Shared._VG.Disease;

/// <summary>
///     vg13 share_contact_diseases() call sites: raised on a mob that touches another (bumps, punches, shakes, grabs,
///     disarms), so pathogens can pass between them. Server only.
/// </summary>
/// <param name="Other">The mob touched.</param>
/// <param name="OwnPart">The part of the toucher doing the touching (hands, feet).</param>
/// <param name="OtherPart">The part of the other mob touched.</param>
/// <param name="Bite">vg13 bites count both sides as bleeding.</param>
/// <param name="Bump">Walked into, rather than touched by hand (for vg13 on_touch()).</param>
[ByRefEvent]
public readonly record struct VgContactEvent(EntityUid Other, VgBodyParts OwnPart, VgBodyParts OtherPart, bool Bite = false, bool Bump = false);

/// <summary>
///     Raised on a mob that just threw up, after the puddle is down.
/// </summary>
[ByRefEvent]
public readonly record struct VgVomitedEvent;
