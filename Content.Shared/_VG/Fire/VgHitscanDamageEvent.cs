using Content.Shared.Damage;

namespace Content.Shared._VG.Fire;

/// <summary>
///     Raised (broadcast) before a hitscan beam deals damage, so server-only effects on the beam's path,
///     like vg13 bad smoke, can change it. Set <see cref="Damage"/> to null to stop the hit.
/// </summary>
[ByRefEvent]
public record struct VgHitscanDamageEvent(EntityUid Gun, EntityUid Target, DamageSpecifier? Damage);
