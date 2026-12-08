namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13's heat ray (projectile/beam/bison): the beam goes on through every mob on its line, hitting each, and
///     only stops at the first thing that isn't one.
/// </summary>
[RegisterComponent]
public sealed partial class VgHitscanPierceComponent : Component;
