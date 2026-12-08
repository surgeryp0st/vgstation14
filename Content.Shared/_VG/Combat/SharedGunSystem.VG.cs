using Content.Shared._VG.Combat;
using Content.Shared.Damage;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
///     VG: vg13 gun firing (code/modules/projectiles/gun.dm Fire()). One shot a click: SS14's burst and full auto modes
///     go, though the gun remembers it was automatic (<see cref="VgGunComponent"/>). Shots fly straight at the tile you
///     clicked (<see cref="VgAimTile"/>), with no spread. Firing delays the shooter's next click by vg13's delay_user (0.4 s) and can't happen
///     during the attack delay; no gun fires faster than that. In zero-g, recoil pushes the shooter back a tile
///     (VgTileMovementSystem).
/// </summary>
public abstract partial class SharedGunSystem
{
    /// <summary>
    ///     vg13 delay_user: 4 deciseconds before the shooter's next click.
    /// </summary>
    public static readonly TimeSpan VgDelayUser = TimeSpan.FromSeconds(0.4);

    /// <summary>
    ///     vg13 gun force and hitsound: a gun used as a club (pistol whipping) does 5 brute.
    /// </summary>
    private const float VgGunForce = 5;

    private static readonly SoundSpecifier VgGunHitSound = new SoundPathSpecifier("/Audio/_VG/weapons/smash.ogg");

    /// <summary>
    ///     vg13 ClickOn() calls face_atom() on what was clicked, so a shooter turns to the shot and stays turned. The
    ///     client doesn't predict it (shooting is server-only), so the server turns them; not while they hold a move
    ///     key, as SS14's interaction facing.
    /// </summary>
    private void VgFaceShot(EntityUid user, EntityCoordinates coordinates)
    {
        if (TryComp<Content.Shared.Movement.Components.InputMoverComponent>(user, out var mover) &&
            (mover.HeldMoveButtons & Content.Shared.Movement.Systems.MoveButtons.AnyDirection) != 0)
            return;

        EntityManager.System<Content.Shared.Interaction.RotateToFaceSystem>()
            .TryFaceCoordinates(user, TransformSystem.ToMapCoordinates(coordinates).Position);
    }

    /// <summary>
    ///     vg13 Fire(): a shot goes from the shooter's tile to the tile of what was clicked (projectile OnFired()
    ///     target = get_turf(original), then a Bresenham line between the two turfs); where on the tile the click
    ///     landed doesn't change its path. So a vg13 shooter's aim is the centre of the clicked thing's tile, or of the
    ///     clicked tile.
    /// </summary>
    public EntityCoordinates VgAimTile(EntityUid user, EntityCoordinates coordinates, EntityUid? target)
    {
        if (!_vgCombat.UsesIntents(user))
            return coordinates;

        if (target is { } clicked && !TerminatingOrDeleted(clicked) && clicked != user &&
            Transform(clicked).MapID == Transform(user).MapID)
        {
            coordinates = Transform(clicked).Coordinates;
        }

        var mapPos = TransformSystem.ToMapCoordinates(coordinates);
        if (mapPos.MapId == MapId.Nullspace)
            return coordinates;

        if (Maps.TryFindGridAt(mapPos, out var gridUid, out var grid))
        {
            var tile = Maps.TileIndicesFor(gridUid, grid, mapPos);
            return Maps.GridTileToLocal(gridUid, grid, tile);
        }

        // Space off any grid: the map's own one-metre tiles.
        var map = Maps.GetMap(mapPos.MapId);
        var centre = new System.Numerics.Vector2(MathF.Floor(mapPos.Position.X) + 0.5f, MathF.Floor(mapPos.Position.Y) + 0.5f);
        return new EntityCoordinates(map, centre);
    }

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

        // Pistol whipping: guns without a melee attack of their own get vg13's.
        if (!HasComp<MeleeWeaponComponent>(gun))
        {
            var melee = new MeleeWeaponComponent
            {
                Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = VgGunForce } },
                HitSound = VgGunHitSound,
                // vg13 has no delay drawing a gun; a melee cooldown on draw would stop it shooting for a second.
                ResetOnHandSelected = false,
            };
            AddComp(gun, melee);
        }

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

        // vg13 attack() on yourself: the gun in your mouth, or Russian roulette.
        if (args.Used.Comp.Target == ent.Owner && _netManager.IsServer)
        {
            var self = new Content.Shared._VG.Guns.VgGunSelfShotAttemptEvent(ent.Owner);
            RaiseLocalEvent(args.Used, ref self);
            if (self.Handled)
            {
                args.Cancel();
                return;
            }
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
        VgFirearmShot(gun, args.User);

        // vg13 play_firesound(): "X fires the gun!", unless it is silenced. A reflex shot says so itself.
        if (_netManager.IsServer && !EntityManager.System<VgAimSystem>().ReflexShot &&
            !(TryComp<Content.Shared._VG.Guns.VgGunPartsComponent>(gun, out var parts) && parts.Quiet))
        {
            EntityManager.System<Content.Shared._VG.Popups.VgPopupSystem>().Visible(args.User,
                Loc.GetString("vg-gun-fires", ("user", Identity.Entity(args.User, EntityManager)), ("gun", gun.Owner)),
                Loc.GetString("vg-gun-fires-self", ("gun", gun.Owner)), null);
        }

        // vg13 attack(): "X fires the gun point blank at Y!"
        if (gun.Comp.Target is { } target && target != args.User && HasComp<MobStateComponent>(target) &&
            _vgCombat.UsesIntents(args.User) && _vgCombat.PointBlank(args.User, target))
        {
            var message = Loc.GetString("vg-gun-point-blank", ("user", Identity.Entity(args.User, EntityManager)),
                ("gun", gun.Owner), ("target", Identity.Entity(target, EntityManager)));
            EntityManager.System<Content.Shared._VG.Popups.VgPopupSystem>().Visible(target, message, message, null);
        }
    }
}
