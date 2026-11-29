namespace Content.Shared._VG.Body;

/// <summary>
///     Raised on a body from SS14's <c>GibBody</c> so vg13 bodies can gib the vg13 way. Whatever it leaves behind goes in
///     <see cref="Gibs"/>, which callers such as the kitchen spike and FTL arrival go on to throw about.
/// </summary>
[ByRefEvent]
public readonly record struct VgGibEvent(HashSet<EntityUid> Gibs);
