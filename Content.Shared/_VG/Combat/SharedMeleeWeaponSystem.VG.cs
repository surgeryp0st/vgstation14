using Content.Shared._VG.Combat;

namespace Content.Shared.Weapons.Melee;

/// <summary>
///     VG: combat is server-only (docs/_VG/port-decisions.md). The attacking client runs none of it; the server's result
///     (hit, miss, sounds, messages, vg13's attack animation) reaches everyone, the attacker included.
/// </summary>
public abstract partial class SharedMeleeWeaponSystem
{
    /// <summary>
    ///     Who the server should leave out of an attack's sounds and effects as having predicted them: nobody, for a
    ///     vg13 mob, whose client doesn't run its attacks.
    /// </summary>
    public EntityUid? VgPredictingUser(EntityUid? user)
    {
        return user is { } u && VgCombat.UsesIntents(u) ? null : user;
    }
}
