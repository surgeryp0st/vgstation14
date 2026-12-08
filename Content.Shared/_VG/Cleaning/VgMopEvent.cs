using Robust.Shared.Map;

namespace Content.Shared._VG.Cleaning;

/// <summary>
///     Raised on a mop (<c>AbsorbentComponent</c>) clicked on something in reach, before SS14's absorbent handling:
///     vg13's mop afterattack() cleans the floor and the messes on it. Set <see cref="Handled"/> to stop SS14's.
/// </summary>
[ByRefEvent]
public record struct VgMopEvent(EntityUid User, EntityUid? Target, EntityCoordinates ClickLocation, bool Handled = false);
