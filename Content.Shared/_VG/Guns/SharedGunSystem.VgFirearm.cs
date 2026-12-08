using Content.Shared._VG.Guns;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
///     VG: vg13's handling for the guns ported from it (<see cref="VgFirearmComponent"/>; guns/projectile.dm).
///     Magazine guns chamber a round as the magazine goes in, and using one in hand takes the magazine out, then
///     unloads the chambered round. Guns loaded shell by shell unload one shell, revolvers that keep their spent
///     casings empty the cylinder, and pump shotguns and bolt-actions chamber the next round. All of it runs on the
///     server, as shooting does.
/// </summary>
public abstract partial class SharedGunSystem
{
    /// <summary>
    ///     vg13 recentpump: a second between pumps.
    /// </summary>
    private static readonly TimeSpan VgPumpDelay = TimeSpan.FromSeconds(1);

    private void VgFirearmInitialize()
    {
        SubscribeLocalEvent<VgFirearmComponent, MapInitEvent>(VgFirearmMapInit);
        SubscribeLocalEvent<VgFirearmComponent, EntInsertedIntoContainerMessage>(VgFirearmInserted);
        SubscribeLocalEvent<VgFirearmComponent, EntRemovedFromContainerMessage>(VgFirearmRemoved);
        SubscribeLocalEvent<VgFirearmComponent, AttemptShootEvent>(VgFirearmAttemptShoot);
        SubscribeLocalEvent<VgFirearmComponent, ExaminedEvent>(VgFirearmExamined);
        SubscribeLocalEvent<VgFirearmComponent, GunRefreshModifiersEvent>(VgFirearmRefreshModifiers);
    }

    /// <summary>
    ///     vg13 energy guns change their fire sound with the mode.
    /// </summary>
    private void VgFirearmRefreshModifiers(Entity<VgFirearmComponent> gun, ref GunRefreshModifiersEvent args)
    {
        if (TryComp<BatteryAmmoProviderComponent>(gun, out var battery) &&
            gun.Comp.Modes.TryGetValue(battery.Prototype, out var mode) && mode.Sound != null)
        {
            args.SoundGunshot = mode.Sound;
        }
    }

    /// <summary>
    ///     An energy gun's mode was switched (vg13 attack_self()): its sound follows, and whoever switched it is told.
    /// </summary>
    public void VgFireModeChanged(EntityUid uid, string projectile, EntityUid? user)
    {
        if (!TryComp<VgFirearmComponent>(uid, out var firearm))
            return;

        RefreshModifiers(uid);
        if (user == null || !firearm.Modes.TryGetValue(projectile, out var mode))
            return;

        if (mode.Name != null)
            PopupSystem.PopupClient(Loc.GetString("vg-gun-mode-set", ("gun", uid), ("mode", mode.Name)), uid, user.Value);

        var charged = TryComp<BatteryAmmoProviderComponent>(uid, out var battery) && battery.Shots > 0;
        Audio.PlayPredicted(charged ? mode.SwitchSound : firearm.ModeEmptySound ?? mode.SwitchSound, uid, user.Value);
    }

    private void VgFirearmMapInit(Entity<VgFirearmComponent> gun, ref MapInitEvent args)
    {
        VgFirearmChamber(gun);
        VgFirearmUpdateIcon(gun);
    }

    private void VgFirearmInserted(Entity<VgFirearmComponent> gun, ref EntInsertedIntoContainerMessage args)
    {
        if (Timing.ApplyingState)
            return;

        // vg13 LoadMag(): chamber_round().
        if (args.Container.ID == MagazineSlot)
            VgFirearmChamber(gun);

        VgFirearmUpdateIcon(gun);
    }

    private void VgFirearmRemoved(Entity<VgFirearmComponent> gun, ref EntRemovedFromContainerMessage args)
    {
        if (Timing.ApplyingState)
            return;

        VgFirearmUpdateIcon(gun);
    }

    /// <summary>
    ///     vg13 chamber_round(): the magazine's next round goes into the empty chamber.
    /// </summary>
    private void VgFirearmChamber(EntityUid gun)
    {
        if (!_netManager.IsServer || !TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber) ||
            LifeStage(gun) < EntityLifeStage.MapInitialized)
            return;

        if (GetMagazineEntity(gun) != null && GetChamberEntity(gun) == null)
            CycleCartridge(gun, chamber);
    }

    /// <summary>
    ///     A pump gun with nothing chambered only clicks.
    /// </summary>
    private void VgFirearmAttemptShoot(Entity<VgFirearmComponent> gun, ref AttemptShootEvent args)
    {
        if (args.Cancelled || !gun.Comp.Pump || gun.Comp.Pumped)
            return;

        args.Cancelled = true;
        if (_netManager.IsServer && TryComp<GunComponent>(gun, out var gunComp))
            Audio.PlayPvs(gunComp.SoundEmpty, gun);
    }

    private void VgFirearmExamined(Entity<VgFirearmComponent> gun, ref ExaminedEvent args)
    {
        // SS14's magazine guns say it themselves.
        if (!gun.Comp.ShowRounds || HasComp<ChamberMagazineAmmoProviderComponent>(gun) ||
            HasComp<BatteryAmmoProviderComponent>(gun))
            return;

        var ev = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref ev);
        args.PushMarkup(Loc.GetString("vg-gun-rounds", ("count", ev.Count)));
    }

    /// <summary>
    ///     vg13 attack_self() on a gun. True if this is a vg13 gun, which handles the use itself.
    /// </summary>
    private bool VgFirearmUse(EntityUid uid, UseInHandEvent args)
    {
        if (!TryComp<VgFirearmComponent>(uid, out var vg))
            return false;

        if (args.Handled)
            return true;

        args.Handled = true;
        if (!_netManager.IsServer)
            return true;

        var user = args.User;
        if (TryComp<ChamberMagazineAmmoProviderComponent>(uid, out _))
        {
            if (GetMagazineEntity(uid) is { } magazine && _slots.TryGetSlot(uid, MagazineSlot, out var slot))
            {
                // RemoveMag()
                if (_slots.TryEjectToHands(uid, slot, user))
                    PopupSystem.PopupEntity(Loc.GetString("vg-gun-pull-magazine", ("magazine", magazine), ("gun", uid)), user, user);
            }
            else if (TryTakeChamberEntity(uid, out var round))
            {
                TransformSystem.SetCoordinates(round.Value, Transform(user).Coordinates);
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-unload", ("round", round.Value), ("gun", uid)), user, user);
                UpdateAmmoCount(uid);
            }
            else
            {
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-nothing-loaded", ("gun", uid)), user, user);
            }
        }
        else if (TryComp<RevolverAmmoProviderComponent>(uid, out var revolver))
        {
            // CHAMBERSPENT: live rounds and spent casings all come out.
            var ev = new GetAmmoCountEvent();
            RaiseLocalEvent(uid, ref ev);
            var any = false;
            foreach (var chamber in revolver.Chambers)
            {
                any |= chamber != null;
            }

            if (any)
            {
                EmptyRevolver((uid, revolver), user);
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-empty", ("gun", uid)), user, user);
            }
            else
            {
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-nothing-loaded", ("gun", uid)), user, user);
            }
        }
        else if (TryComp<BallisticAmmoProviderComponent>(uid, out var ballistic))
        {
            if (vg.Pump)
                VgFirearmPump((uid, vg), (uid, ballistic), user);
            else if (VgFirearmTakeRound(uid, user) is { } round)
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-unload", ("round", round), ("gun", uid)), user, user);
            else
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-nothing-loaded", ("gun", uid)), user, user);
        }

        VgFirearmUpdateIcon((uid, vg));
        return true;
    }

    /// <summary>
    ///     Takes the next round out of a gun loaded shell by shell and leaves it at the user's feet.
    /// </summary>
    private EntityUid? VgFirearmTakeRound(EntityUid gun, EntityUid user)
    {
        var coordinates = Transform(user).Coordinates;
        var take = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), coordinates, user);
        RaiseLocalEvent(gun, take);
        UpdateAmmoCount(gun);

        if (take.Ammo.Count == 0 || take.Ammo[0].Entity is not { } round)
            return null;

        TransformSystem.SetCoordinates(round, coordinates);
        return round;
    }

    /// <summary>
    ///     vg13 pump(): the chambered shell is thrown out and the next one chambered. Here the chambered shell is
    ///     still the first in the tube, and a fired one has left already.
    /// </summary>
    private void VgFirearmPump(Entity<VgFirearmComponent> gun, Entity<BallisticAmmoProviderComponent> ballistic, EntityUid user)
    {
        if (Timing.CurTime < gun.Comp.NextPump)
            return;

        gun.Comp.NextPump = Timing.CurTime + VgPumpDelay;
        Audio.PlayPvs(gun.Comp.PumpSound, user);

        if (gun.Comp.Pumped && VgFirearmTakeRound(gun, user) is { } live)
            EjectCartridge(live);

        gun.Comp.Pumped = GetBallisticShots(ballistic.Comp) > 0;
    }

    /// <summary>
    ///     After a shot: a pump gun needs pumping again, and vg13's AUTOMAGDROP drops the emptied magazine.
    /// </summary>
    private void VgFirearmShot(EntityUid uid, EntityUid user)
    {
        if (!TryComp<VgFirearmComponent>(uid, out var vg))
            return;

        vg.Pumped = false;

        if (vg.AutoMagDrop && _netManager.IsServer && GetChamberEntity(uid) == null &&
            GetMagazineEntity(uid) is { } magazine && _slots.TryGetSlot(uid, MagazineSlot, out var slot))
        {
            var count = new GetAmmoCountEvent();
            RaiseLocalEvent(magazine, ref count);
            if (count.Count == 0 && _slots.TryEjectToHands(uid, slot, user, true))
                Audio.PlayPvs(vg.MagDropSound, user);
        }

        VgFirearmUpdateIcon((uid, vg));
    }

    /// <summary>
    ///     vg13 update_icon() for the ballistic guns: the state names the magazine, the rounds left and whether one is
    ///     chambered. Energy guns work theirs out on the client from the charge.
    /// </summary>
    private void VgFirearmUpdateIcon(Entity<VgFirearmComponent> gun)
    {
        if (!_netManager.IsServer || gun.Comp.State is not { } state || gun.Comp.ChargeStep > 0)
            return;

        var ammo = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref ammo);
        var chambered = ammo.Count > 0;

        if (HasComp<ChamberMagazineAmmoProviderComponent>(gun))
        {
            chambered = GetChamberEntity(gun) != null;
            var magazine = GetMagazineEntity(gun);
            if (magazine != null)
            {
                var size = new GetAmmoCountEvent();
                RaiseLocalEvent(magazine.Value, ref size);
                if (!gun.Comp.MagStates.TryGetValue(size.Capacity, out var suffix))
                    gun.Comp.MagStates.TryGetValue(0, out suffix);

                state += (suffix ?? string.Empty).Replace("{max}", size.Capacity.ToString());
            }
            else
            {
                state += gun.Comp.NoMag;
            }

            if (magazine != null && gun.Comp.AmmoStep > 0 && (chambered || gun.Comp.EmptyMag == null))
            {
                // BYOND round(n, step)
                var step = gun.Comp.AmmoStep;
                state += ((int) MathF.Floor((float) ammo.Count / step + 0.5f) * step).ToString();
            }
            else if (!chambered)
            {
                state += magazine != null && gun.Comp.EmptyMag != null ? gun.Comp.EmptyMag : gun.Comp.Empty;
            }
        }
        else if (!chambered)
        {
            state += gun.Comp.Empty;
        }

        Appearance.SetData(gun, VgFirearmVisuals.State, state);
    }
}
