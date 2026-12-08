using Content.Shared._VG.Guns;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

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
        SubscribeLocalEvent<VgFirearmComponent, GetVerbsEvent<AlternativeVerb>>(VgFirearmAltVerb);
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
        if (args.Cancelled)
            return;

        // vg13 afterattack() on the gatling guns and the Hecate.
        if (TryComp<Content.Shared._VG.Wield.VgWieldComponent>(gun, out var wield) && wield.RequiredToFire &&
            !(TryComp<Content.Shared.Wieldable.Components.WieldableComponent>(gun, out var wieldable) && wieldable.Wielded))
        {
            args.Cancelled = true;
            if (_netManager.IsServer)
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-must-wield", ("gun", gun.Owner)), args.User, args.User);
            return;
        }

        // vg13 choose_projectile(): the Roulette Revolver's next shot is anyone's guess.
        if (gun.Comp.Roulette.Count > 0 && _netManager.IsServer && TryComp<BasicEntityAmmoProviderComponent>(gun, out var basic))
        {
            basic.Proto = gun.Comp.Roulette[Random.Next(gun.Comp.Roulette.Count)];
            Dirty(gun.Owner, basic);
        }

        if (!gun.Comp.Pump || gun.Comp.Pumped)
            return;

        args.Cancelled = true;
        if (_netManager.IsServer && TryComp<GunComponent>(gun, out var gunComp))
            Audio.PlayPvs(gunComp.SoundEmpty, gun);
    }

    /// <summary>
    ///     For shots that don't come through the trigger (a burst's).
    /// </summary>
    public void VgFirearmRefreshIcon(EntityUid uid)
    {
        if (TryComp<VgFirearmComponent>(uid, out var vg))
            VgFirearmUpdateIcon((uid, vg));
    }

    /// <summary>
    ///     vg13 guns that pick their fire sound when made.
    /// </summary>
    public void VgSetGunshotSound(Entity<GunComponent> gun, Robust.Shared.Audio.SoundSpecifier sound)
    {
        gun.Comp.SoundGunshot = sound;
        Dirty(gun);
        RefreshModifiers((gun.Owner, gun.Comp));
    }

    private void VgFirearmExamined(Entity<VgFirearmComponent> gun, ref ExaminedEvent args)
    {
        // vg13 gatling laser examine().
        if (gun.Comp.PowerMeter)
        {
            var (charge, max) = _battery.GetCharge(gun.Owner);
            if (max > 0)
                args.PushMarkup(Loc.GetString("vg-gun-power-meter", ("percent", MathF.Round(charge / max * 100, 2))));
        }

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
            // vg13's Russian revolver: attack_self() spins the cylinder.
            if (vg.SpinOnUse)
            {
                SpinRevolver((uid, revolver), user);
                return true;
            }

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
    ///     vg13 attack_self() on the energy guns that are worked by hand: the Righteous Bison is pumped up a pull at
    ///     a time, the energy shotgun is pumped before every shot. The other energy guns switch mode (SS14's
    ///     <see cref="BatteryWeaponFireModesSystem"/>, which this runs before: <see cref="VgEnergyGunUseSystem"/>).
    /// </summary>
    public void VgFirearmEnergyUse(Entity<VgFirearmComponent> gun, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<BatteryAmmoProviderComponent>(gun, out var battery) ||
            gun.Comp.HandPump <= 0 && !gun.Comp.Pump)
        {
            return;
        }

        args.Handled = true;
        if (!_netManager.IsServer)
            return;

        var user = args.User;
        if (gun.Comp.HandPump > 0)
        {
            // vg13: half a second a pull.
            if (Timing.CurTime < gun.Comp.NextPump)
                return;

            gun.Comp.NextPump = Timing.CurTime + TimeSpan.FromSeconds(0.5);
            _battery.ChangeCharge(gun.Owner, gun.Comp.HandPump);
            var full = _battery.IsFull(gun.Owner);
            Audio.PlayPvs(full ? gun.Comp.HandPumpFullSound : gun.Comp.HandPumpSound, gun);
            PopupSystem.PopupEntity(Loc.GetString(full ? "vg-gun-bison-pump-full" : "vg-gun-bison-pump"), user, user);
            UpdateShots((gun.Owner, battery));
            return;
        }

        // vg13 energy shotgun pump(): a second between pumps, and only with a shot's charge left.
        if (Timing.CurTime < gun.Comp.NextPump)
            return;

        if (battery.Shots <= 0)
        {
            if (TryComp<GunComponent>(gun, out var gunComp))
                Audio.PlayPvs(gunComp.SoundEmpty, gun);
            return;
        }

        gun.Comp.NextPump = Timing.CurTime + VgPumpDelay;
        gun.Comp.Pumped = true;
        Audio.PlayPvs(gun.Comp.PumpSound, gun);
    }

    /// <summary>
    ///     vg13's Russian revolver New(): one round, and a spin so nobody knows where it is.
    /// </summary>
    private void VgFirearmRevolverInit(Entity<RevolverAmmoProviderComponent> ent)
    {
        if (!TryComp<VgFirearmComponent>(ent, out var vg) || vg.StartRounds <= 0)
            return;

        for (var i = vg.StartRounds; i < ent.Comp.Capacity; i++)
        {
            ent.Comp.Chambers[i] = null;
        }

        if (_netManager.IsServer)
            ent.Comp.CurrentIndex = Random.Next(ent.Comp.Capacity);
    }

    /// <summary>
    ///     vg13 AltClick() on the energy shotgun: the toggle between its modes.
    /// </summary>
    private void VgFirearmAltVerb(Entity<VgFirearmComponent> gun, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!gun.Comp.ModeAltClick || !args.CanAccess || !args.CanInteract ||
            !TryComp<BatteryWeaponFireModesComponent>(gun, out var modes))
        {
            return;
        }

        var fireModes = modes.FireModes;
        if (fireModes.Count < 2)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-gun-toggle-mode"),
            Priority = 2,
            Act = () => EntityManager.System<BatteryWeaponFireModesSystem>().TryCycleFireMode((gun.Owner, modes), user),
        });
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

        // vg13: "X fires a [projectile] from their Roulette Revolver!"
        if (vg.Roulette.Count > 0 && _netManager.IsServer && TryComp<BasicEntityAmmoProviderComponent>(uid, out var basic) &&
            ProtoMan.TryIndex<EntityPrototype>(basic.Proto, out var shot))
        {
            PopupSystem.PopupEntity(Loc.GetString("vg-gun-roulette-fires", ("user", user), ("shot", shot.Name), ("gun", uid)),
                user, Content.Shared.Popups.PopupType.MediumCaution);
        }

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
        else if (gun.Comp.PercentStep > 0)
        {
            // vg13 Ceiling(current_shells / max_shells * 100, step)
            var step = gun.Comp.PercentStep;
            var percent = ammo.Capacity > 0 ? 100f * ammo.Count / ammo.Capacity : 0;
            state += ((int) MathF.Ceiling(percent / step) * step).ToString();
        }
        else if (!chambered)
        {
            state += gun.Comp.Empty;
        }

        Appearance.SetData(gun, VgFirearmVisuals.State, state);
    }
}
