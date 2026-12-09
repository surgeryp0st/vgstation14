using Content.Server.Administration.Logs;
using Content.Server.Destructible;
using Content.Server.Effects;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Camera;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;

namespace Content.Server.Projectiles;

public sealed partial class ProjectileSystem : SharedProjectileSystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private Content.Shared._VG.Armor.VgArmorSystem _vgArmor = default!; // VG
    [Dependency] private ColorFlashEffectSystem _color = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private DestructibleSystem _destructibleSystem = default!;
    [Dependency] private GunSystem _guns = default!;
    [Dependency] private SharedCameraRecoilSystem _sharedCameraRecoil = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ProjectileComponent, StartCollideEvent>(OnStartCollide);
    }

    private void OnStartCollide(EntityUid uid, ProjectileComponent component, ref StartCollideEvent args)
    {
        // This is so entities that shouldn't get a collision are ignored.
        if (args.OurFixtureId != ProjectileFixture || !args.OtherFixture.Hard
            || component.ProjectileSpent || component is { Weapon: null, OnlyCollideWhenShot: true })
            return;

        VgCollide(uid, component, args.OtherEntity, args.OurBody.LinearVelocity); // VG: also called by vg13 tile flight
    }

    /// <summary>
    ///     VG: SS14's projectile hit, split out of <see cref="OnStartCollide"/> so vg13's tile flight
    ///     (<c>VgBulletSystem</c>) can hit what is on its tiles. A vg13 bullet (<paramref name="vg"/>) leaves out
    ///     SS14's red flash, impact sound, camera kick and impact effect: it has vg13's own.
    /// </summary>
    public void VgCollide(EntityUid uid, ProjectileComponent component, EntityUid target, System.Numerics.Vector2 velocity, bool vg = false)
    {
        // it's here so this check is only done once before possible hit
        var attemptEv = new ProjectileReflectAttemptEvent(uid, component, false);
        RaiseLocalEvent(target, ref attemptEv);
        if (attemptEv.Cancelled)
        {
            SetShooter(uid, component, target);
            return;
        }

        var damageEv = new BeforeProjectileHitEvent(component.Damage, target, component.Shooter);
        RaiseLocalEvent(uid, ref damageEv);
        var ev = new ProjectileHitEvent(damageEv.Damage * _damageableSystem.UniversalProjectileDamageModifier, target, component.Shooter);
        RaiseLocalEvent(uid, ref ev);

        var otherName = ToPrettyString(target);
        var damageRequired = _destructibleSystem.DestroyedAt(target);
        if (TryComp<DamageableComponent>(target, out var damageableComponent))
        {
            damageRequired -= _damageableSystem.GetTotalDamage((target, damageableComponent));
            damageRequired = FixedPoint2.Max(damageRequired, FixedPoint2.Zero);
        }

        // VG: vg13 shots hit the shooter's selected zone, can narrowly miss, and check bullet/laser armor.
        var vgDamage = _vgArmor.AimShot(uid, target, component.Shooter, ev.Damage);
        // VG: vg13 bullet_hitting(): the hunting rifle's rounds do six times their damage to animals.
        if (vgDamage != null && component.Weapon is { } vgWeapon && !HasComp<Content.Shared._VG.Body.VgBodyComponent>(target) &&
            HasComp<Content.Shared.Mobs.Components.MobStateComponent>(target) &&
            EntityManager.System<Content.Shared._VG.Combat.VgProjectileSystem>().GetGun(vgWeapon) is { AnimalDamage: not 1 } vgGun)
        {
            vgDamage *= vgGun.AnimalDamage;
        }
        DamageSpecifier damage = new(); // VG
        if (vgDamage != null && _damageableSystem.TryChangeDamage((target, damageableComponent), vgDamage, out damage, component.IgnoreResistances, origin: component.Shooter))
        {
            if (!Deleted(target) && !vg) // VG
            {
                _color.RaiseEffect(Color.Red, new List<EntityUid> { target }, Filter.Pvs(target, entityManager: EntityManager));
            }

            var shotByString = Exists(component.Shooter)
                ? $"{ToPrettyString(component.Shooter!.Value):user}"
                : "a now deleted entity (grenade?)";

            _adminLogger.Add(LogType.BulletHit,
                LogImpact.Medium,
                $"Projectile {ToPrettyString(uid):projectile} shot by {shotByString} hit {otherName:target} and dealt {damage:damage} damage");


            component.ProjectileSpent = !TryPenetrate((uid, component), damage, damageRequired);
        }
        else
        {
            component.ProjectileSpent = !(vg && _vgArmor.ShotMissed); // VG: a vg13 shot that narrowly missed flies on
        }

        if (!Deleted(target) && !vg) // VG
        {
            _guns.PlayImpactSound(target, damage, component.SoundHit, component.ForceSound);

            if (!velocity.IsLengthZero()) // VG: velocity
                _sharedCameraRecoil.KickCamera(target, velocity.Normalized()); // VG: velocity
        }

        if (component.DeleteOnCollide && component.ProjectileSpent)
            QueueDel(uid);

        if (component.ImpactEffect != null && !vg && TryComp(uid, out TransformComponent? xform)) // VG
        {
            RaiseNetworkEvent(new ImpactEffectEvent(component.ImpactEffect, GetNetCoordinates(xform.Coordinates)), Filter.Pvs(xform.Coordinates, entityMan: EntityManager));
        }
    }

    private bool TryPenetrate(Entity<ProjectileComponent> projectile, DamageSpecifier damage, FixedPoint2 damageRequired)
    {
        // If penetration is to be considered, we need to do some checks to see if the projectile should stop.
        if (projectile.Comp.PenetrationThreshold == 0)
            return false;

        // If a damage type is required, stop the bullet if the hit entity doesn't have that type.
        if (projectile.Comp.PenetrationDamageTypeRequirement != null)
        {
            foreach (var requiredDamageType in projectile.Comp.PenetrationDamageTypeRequirement)
            {
                if (damage.DamageDict.Keys.Contains(requiredDamageType))
                    continue;

                return false;
            }
        }

        // If the object won't be destroyed, it "tanks" the penetration hit.
        if (damage.GetTotal() < damageRequired)
        {
            return false;
        }

        if (!projectile.Comp.ProjectileSpent)
        {
            projectile.Comp.PenetrationAmount += damageRequired;
            // The projectile has dealt enough damage to be spent.
            if (projectile.Comp.PenetrationAmount >= projectile.Comp.PenetrationThreshold)
            {
                return false;
            }
        }

        return true;
    }
}
