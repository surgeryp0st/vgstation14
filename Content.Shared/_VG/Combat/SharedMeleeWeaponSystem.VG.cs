using Content.Shared._VG.Combat;

namespace Content.Shared.Weapons.Melee;

/// <summary>
///     VG: combat is server-only (docs/_VG/port-decisions.md). The attacking client runs none of it; it only swings at
///     once, so a click feels answered before the server's result (hit, miss, sounds, messages) arrives.
/// </summary>
public abstract partial class SharedMeleeWeaponSystem
{
    /// <summary>
    ///     The attacker's lunge towards <paramref name="target"/> with whatever they'd hit it with, and nothing else.
    ///     For the attacking client, where the attack itself isn't run.
    /// </summary>
    public void VgSwingFeedback(EntityUid user, EntityUid target)
    {
        if (!TryGetWeapon(user, out var weaponUid, out var weapon) || !TryComp(target, out TransformComponent? targetXform))
            return;

        DoLungeAnimation(user, weaponUid, weapon.Angle, TransformSystem.ToMapCoordinates(targetXform.Coordinates), weapon.Range, weapon.Animation);
    }

    /// <summary>
    ///     Who the server should leave out of an attack's sounds and effects as having predicted them: nobody, for a
    ///     vg13 mob, whose client doesn't run its attacks.
    /// </summary>
    public EntityUid? VgPredictingUser(EntityUid? user)
    {
        return user is { } u && VgCombat.UsesIntents(u) ? null : user;
    }
}
