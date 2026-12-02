using Content.Shared._VG.Combat;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
///     VG: vg13 gun firing (code/modules/projectiles/gun.dm Fire()). One shot a click: SS14's burst and full auto modes
///     go, though the gun remembers it was automatic (<see cref="VgGunComponent"/>). Shots fly straight where you
///     clicked, with no spread. Firing delays the shooter's next click by vg13's delay_user (0.4 s) and can't happen
///     during the attack delay; no gun fires faster than that. In zero-g, recoil pushes the shooter back a tile
///     (VgTileMovementSystem).
/// </summary>
public abstract partial class SharedGunSystem
{
    /// <summary>
    ///     vg13 delay_user: 4 deciseconds before the shooter's next click.
    /// </summary>
    public static readonly TimeSpan VgDelayUser = TimeSpan.FromSeconds(0.4);

    private void VgInitialize()
    {
        SubscribeLocalEvent<GunComponent, GunRefreshModifiersEvent>(VgOnRefreshModifiers);
        SubscribeLocalEvent<GunComponent, GunShotEvent>(VgOnGunShot);
        SubscribeLocalEvent<VgIntentComponent, ShotAttemptedEvent>(VgOnShotAttempted);
    }

    private void VgMapInit(Entity<GunComponent> gun)
    {
        var vg = EnsureComp<VgGunComponent>(gun);
        vg.Automatic = (gun.Comp.AvailableModes & (SelectiveFire.Burst | SelectiveFire.FullAuto)) != 0;
        Dirty(gun.Owner, vg);

        gun.Comp.AvailableModes = SelectiveFire.SemiAuto;
        gun.Comp.SelectedMode = SelectiveFire.SemiAuto;
        Dirty(gun);
    }

    private void VgOnRefreshModifiers(Entity<GunComponent> gun, ref GunRefreshModifiersEvent args)
    {
        // Straight where you clicked.
        args.MinAngle = Angle.Zero;
        args.MaxAngle = Angle.Zero;
        args.AngleIncrease = Angle.Zero;

        // Never faster than vg13's delay_user allows clicking, or the gun's own vg13 fire_delay.
        var delay = (float) VgDelayUser.TotalSeconds;
        if (EntityManager.System<VgProjectileSystem>().GetGun(gun) is { } vgGun)
            delay = MathF.Max(delay, vgGun.FireDelay);
        args.FireRate = MathF.Min(args.FireRate, 1 / delay);
    }

    private void VgOnShotAttempted(Entity<VgIntentComponent> ent, ref ShotAttemptedEvent args)
    {
        var aim = EntityManager.System<VgAimSystem>();

        // A reflex shot in gun mode isn't a click.
        if (aim.ReflexShot)
            return;

        // vg13 ClickOn(): no clicks during the attack delay.
        if (_vgCombat.AttackDelayed(ent))
        {
            args.Cancel();
            return;
        }

        // vg13 gun mode: aim rather than shoot.
        if (args.Used.Comp.ShootCoordinates is { } where && aim.TryAim(ent, args.Used, args.Used.Comp.Target, where))
        {
            args.Cancel();
            return;
        }

        // Someone held up firing a gun is using an item.
        aim.TargetActed(ent, VgHeldUpAction.Clicked);
    }

    private void VgOnGunShot(Entity<GunComponent> gun, ref GunShotEvent args)
    {
        _vgCombat.DelayNextAttack(args.User, VgDelayUser);
    }
}
