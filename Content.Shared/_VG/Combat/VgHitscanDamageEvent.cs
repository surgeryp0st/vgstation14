using Content.Shared.Damage;

namespace Content.Shared._VG.Combat;

/// <summary>
///     Raised (broadcast) before a hitscan beam deals its damage, so server-only vg13 effects can change it
///     (bad smoke halving a beam, VgFireSmokeSystem).
/// </summary>
[ByRefEvent]
public record struct VgHitscanDamageEvent(EntityUid Gun, EntityUid Target, DamageSpecifier Damage);
