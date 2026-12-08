using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Combat;

/// <summary>
///     Looks up vg13 projectile and gun stats (<see cref="VgProjectilePrototype"/>, <see cref="VgGunPrototype"/>) by
///     entity prototype, through its parents, and applies a projectile's vg13 effects (bullet_act()'s apply_effects()).
/// </summary>
public sealed partial class VgProjectileSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VgStatusSystem _status = default!;

    public VgProjectilePrototype? GetProjectile(EntityUid uid)
    {
        return Get<VgProjectilePrototype>(uid);
    }

    public VgGunPrototype? GetGun(EntityUid uid)
    {
        return Get<VgGunPrototype>(uid);
    }

    private T? Get<T>(EntityUid uid) where T : class, IPrototype
    {
        if (MetaData(uid).EntityPrototype is not { } entity)
            return null;

        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(entity.ID, includeSelf: true))
        {
            if (_proto.TryIndex<T>(parent.ID, out var found))
                return found;
        }

        return null;
    }

    /// <summary>
    ///     The shot's vg13 damage, as a specifier.
    /// </summary>
    public DamageSpecifier Damage(VgProjectilePrototype shot, bool human = false)
    {
        var damage = new DamageSpecifier();
        if (human && shot.HumanDamage is { } humane && _proto.TryIndex<DamageTypePrototype>(shot.DamageType, out var humaneType))
            damage.DamageDict[humaneType.ID] = humane;
        else if (shot.Damage > 0 && _proto.TryIndex<DamageTypePrototype>(shot.DamageType, out var type))
            damage.DamageDict[type.ID] = shot.Damage;
        return damage;
    }

    /// <summary>
    ///     vg13 apply_effects(): the shot's stun, weaken, paralysis, agony, stutter, eye blur and jitter.
    /// </summary>
    public void ApplyEffects(EntityUid target, VgProjectilePrototype shot, bool noStun = false)
    {
        if (shot.Stun > 0 && !noStun)
            _status.Stun(target, shot.Stun);
        if (shot.Weaken > 0 && !noStun)
            _status.Knockdown(target, shot.Weaken);
        if (shot.Paralyze > 0)
            _status.Paralyse(target, shot.Paralyze);
        if (shot.Agony > 0)
            _status.AdjustHalloss(target, shot.Agony);
        if (shot.Stutter > 0)
            _status.Stutter(target, shot.Stutter);
        if (shot.Eyeblur > 0)
            _status.AdjustBlur(target, shot.Eyeblur);
        if (shot.Jittery > 0)
            _status.Jitter(target, shot.Jittery);
        if (shot.Irradiate > 0)
            EntityManager.System<Content.Shared._VG.Radiation.VgRadiationSystem>().Irradiate(target, shot.Irradiate);

        // What only the server can do (contamination, DNA, vomit).
        var ev = new VgShotEffectsEvent(shot);
        RaiseLocalEvent(target, ref ev);
    }
}

/// <summary>
///     Raised on a mob a vg13 shot's effects were applied to (vg13 on_hit()).
/// </summary>
[ByRefEvent]
public readonly record struct VgShotEffectsEvent(VgProjectilePrototype Shot);
