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

        // vg13's energy shotgun AltClick(): a toggle only its holder hears.
        if (firearm.ModeAltClick)
        {
            if (_netManager.IsServer)
            {
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-toggle-flick", ("mode", mode.Name ?? string.Empty)), uid, user.Value);
                Audio.PlayEntity(mode.SwitchSound, user.Value, uid);
            }

            return;
        }

        if (mode.Name != null)
            PopupSystem.PopupClient(Loc.GetString("vg-gun-mode-set", ("gun", uid), ("mode", mode.Name)), uid, user.Value);

        var charged = TryComp<BatteryAmmoProviderComponent>(uid, out var battery) && battery.Shots > 0;
        Audio.PlayPredicted(charged ? mode.SwitchSound : firearm.ModeEmptySound ?? mode.SwitchSound, uid, user.Value);
    }

    /// <summary>
    ///     vg13's L6 cover: the magazine only moves with it open.
    /// </summary>
    private void VgFirearmSetCover(Entity<VgFirearmComponent> gun, bool open)
    {
        gun.Comp.CoverOpen = open;
        _slots.SetLock(gun.Owner, MagazineSlot, !open);
    }

    /// <summary>
    ///     vg13 L6 attack_hand() with the cover open: the magazine comes out. And its attackby() with it closed.
    /// </summary>
    public bool VgFirearmCoverInteract(Entity<VgFirearmComponent> gun, EntityUid user, EntityUid? used)
    {
        if (!gun.Comp.Cover || !_slots.TryGetSlot(gun.Owner, MagazineSlot, out var slot))
            return false;

        if (used != null)
        {
            if (gun.Comp.CoverOpen || slot.Whitelist == null || _whitelistSystem.IsWhitelistFail(slot.Whitelist, used.Value))
                return false;

            PopupSystem.PopupClient(Loc.GetString("vg-gun-cover-closed-mag", ("gun", gun.Owner)), gun, user);
            return true;
        }

        if (!gun.Comp.CoverOpen || !slot.HasItem)
            return false;

        if (_netManager.IsServer && _slots.TryEjectToHands(gun.Owner, slot, user))
        {
            PopupSystem.PopupEntity(Loc.GetString("vg-gun-cover-remove-mag", ("gun", gun.Owner)), user, user);
            VgFirearmUpdateIcon(gun);
        }

        return true;
    }

    /// <summary>
    ///     vg13 pump guns' current_shell: the fired casing stays in the gun until the next pump throws it out.
    /// </summary>
    protected bool VgFirearmKeepCasing(EntityUid gun, EntityUid casing)
    {
        if (!TryComp<VgFirearmComponent>(gun, out var vg) || !vg.Pump || !HasComp<BallisticAmmoProviderComponent>(gun))
            return false;

        var chamber = Containers.EnsureContainer<ContainerSlot>(gun, VgSpentChamber);
        return Containers.Insert(casing, chamber);
    }

    public const string VgSpentChamber = "vg_spent_chamber";

    /// <summary>
    ///     vg13 pump() and the gatling gun: a casing goes a tile or two off to the side of or behind the holder.
    /// </summary>
    public void VgThrowCasing(EntityUid casing, EntityUid user)
    {
        TransformSystem.SetCoordinates(casing, Transform(user).Coordinates.Offset(Random.NextVector2(EjectOffset)));
        TransformSystem.SetLocalRotation(casing, Random.NextAngle());
        var facing = Transform(user).LocalRotation.GetCardinalDir().ToAngle();
        var turns = new[] { -45, -90, -90, -135, -135 };
        var turn = turns[Random.Next(turns.Length)];
        var direction = (facing - Angle.FromDegrees(turn)).ToWorldVec();
        ThrowingSystem.TryThrow(casing, direction * Random.Next(1, 3), Content.Shared._VG.Movement.VgTileMovementSystem.DefaultThrowSpeed,
            user, recoil: false, playSound: false);

        if (TryComp<CartridgeAmmoComponent>(casing, out var cartridge))
            Audio.PlayPvs(cartridge.EjectSound, casing);
    }

    private void VgFirearmMapInit(Entity<VgFirearmComponent> gun, ref MapInitEvent args)
    {
        if (gun.Comp.Cover)
            VgFirearmSetCover(gun, gun.Comp.CoverOpen);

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

        // vg13 L6 can_discharge()
        if (gun.Comp.CoverOpen)
        {
            args.Cancelled = true;
            if (_netManager.IsServer)
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-cover-open", ("gun", gun.Owner)), args.User, args.User);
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

        // vg13's energy shotgun examine(), for whoever holds it.
        if (gun.Comp.ModeAltClick && TryComp<BatteryAmmoProviderComponent>(gun, out var provider) &&
            gun.Comp.Modes.TryGetValue(provider.Prototype, out var current) && current.Name != null &&
            Transform(gun).ParentUid == args.Examiner)
        {
            args.PushMarkup(Loc.GetString("vg-gun-toggle-examine", ("mode", current.Name)));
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
        if (vg.Cover)
        {
            // vg13 L6 attack_self(): the cover, not the magazine.
            VgFirearmSetCover((uid, vg), !vg.CoverOpen);
            PopupSystem.PopupEntity(Loc.GetString(vg.CoverOpen ? "vg-gun-cover-opened" : "vg-gun-cover-closed", ("gun", uid)), user, user);
        }
        else if (TryComp<ChamberMagazineAmmoProviderComponent>(uid, out _))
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
                VgFirearmNothingLoaded(uid, user);
            }
        }
        else if (TryComp<RevolverAmmoProviderComponent>(uid, out var revolver))
        {
            // vg13's Russian revolver: attack_self() spins the cylinder.
            if (vg.SpinOnUse)
            {
                VgRussianSpin((uid, revolver), user, false);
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
                VgFirearmNothingLoaded(uid, user);
            }
        }
        else if (TryComp<BallisticAmmoProviderComponent>(uid, out var ballistic))
        {
            // vg13's hunting rifle attack_self(): wielded and out of rounds, it is let go of instead of pumped.
            if (vg.Pump && GetBallisticShots(ballistic) == 0 &&
                TryComp<Content.Shared.Wieldable.Components.WieldableComponent>(uid, out var wieldable) &&
                wieldable is { Wielded: true, UnwieldOnUse: false })
            {
                EntityManager.System<Content.Shared.Wieldable.SharedWieldableSystem>().TryUnwield((uid, wieldable), user);
            }
            else if (vg.Pump)
                VgFirearmPump((uid, vg), (uid, ballistic), user);
            else if (VgFirearmTakeRound(uid, user) is { } round)
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-unload", ("round", round), ("gun", uid)), user, user);
            else
                VgFirearmNothingLoaded(uid, user);
        }

        VgFirearmUpdateIcon((uid, vg));
        return true;
    }

    /// <summary>
    ///     vg13 RemoveMag(), from the "Remove Ammo / Magazine" verb: the magazine comes out into the user's hands,
    ///     whatever the L6's cover is doing.
    /// </summary>
    public bool VgFirearmRemoveMag(Entity<VgFirearmComponent> gun, EntityUid user)
    {
        if (!_netManager.IsServer || GetMagazineEntity(gun) is not { } magazine || !_slots.TryGetSlot(gun.Owner, MagazineSlot, out var slot))
            return false;

        var locked = slot.Locked;
        _slots.SetLock(gun.Owner, MagazineSlot, false);
        var out_ = _slots.TryEjectToHands(gun.Owner, slot, user);
        _slots.SetLock(gun.Owner, MagazineSlot, locked);
        if (!out_)
            return false;

        PopupSystem.PopupEntity(Loc.GetString("vg-gun-pull-magazine", ("magazine", magazine), ("gun", gun.Owner)), user, user);
        VgFirearmUpdateIcon(gun);
        return true;
    }

    /// <summary>
    ///     vg13 attack_self() with nothing left to unload: a silencer on the gun is unscrewed. (vg13's "Nothing
    ///     loaded" is only for a gun used without being in hand.)
    /// </summary>
    private void VgFirearmNothingLoaded(EntityUid uid, EntityUid user)
    {
        var ev = new VgGunRemoveAttachEvent(user);
        RaiseLocalEvent(uid, ref ev);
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
        Appearance.SetData(gun, VgFirearmVisuals.Pumped, true);
        Audio.PlayPvs(gun.Comp.PumpSound, gun);
    }

    /// <summary>
    ///     A round fired without the gun's Shoot() (a gun in the mouth): spent, and out of the gun as it would be.
    /// </summary>
    public void VgSpendCartridge(EntityUid gun, Entity<CartridgeAmmoComponent> round)
    {
        SetCartridgeSpent(round, round.Comp, true);
        if (round.Comp.DeleteOnSpawn)
            Del(round);
        else if (!Containers.IsEntityInContainer(round) && !VgFirearmKeepCasing(gun, round))
            EjectCartridge(round);
    }

    /// <summary>
    ///     vg13's Russian revolver Spin(): the cylinder is shuffled, and everyone sees it spun.
    ///     vg13 also rerolls by the spinner's luck; mobs have no luck here yet.
    /// </summary>
    private void VgRussianSpin(Entity<RevolverAmmoProviderComponent> ent, EntityUid user, bool loaded)
    {
        var name = Content.Shared.IdentityManagement.Identity.Entity(user, EntityManager);
        EntityManager.System<Content.Shared._VG.Popups.VgPopupSystem>().Visible(user,
            Loc.GetString(loaded ? "vg-gun-roulette-load" : "vg-gun-roulette-spin", ("user", name)),
            Loc.GetString(loaded ? "vg-gun-roulette-load-self" : "vg-gun-roulette-spin-self"), null);
        Audio.PlayPvs(ent.Comp.SoundSpin, user);

        var count = new GetAmmoCountEvent();
        RaiseLocalEvent(ent, ref count);
        if (count.Count <= 0)
            return;

        // shuffle(loaded)
        for (var i = ent.Comp.Capacity - 1; i > 0; i--)
        {
            var j = Random.Next(i + 1);
            (ent.Comp.Chambers[i], ent.Comp.Chambers[j]) = (ent.Comp.Chambers[j], ent.Comp.Chambers[i]);
            (ent.Comp.AmmoSlots[i], ent.Comp.AmmoSlots[j]) = (ent.Comp.AmmoSlots[j], ent.Comp.AmmoSlots[i]);
        }

        Dirty(ent);
        UpdateAmmoCount(ent);
    }

    /// <summary>
    ///     vg13's Russian revolver attackby(): a round, or one round out of a box, goes in and the cylinder is spun;
    ///     anything else used on it just spins it. True if this is that revolver.
    /// </summary>
    public bool VgRussianInteract(Entity<VgFirearmComponent> gun, EntityUid user, EntityUid used)
    {
        if (!gun.Comp.SpinOnUse || !TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
            return false;

        if (!_netManager.IsServer)
            return true;

        Entity<RevolverAmmoProviderComponent> ent = (gun.Owner, revolver);
        var loaded = false;
        EntityUid? round = null;
        var fromBox = false;
        if (HasComp<CartridgeAmmoComponent>(used))
        {
            round = used;
        }
        else if (TryComp<BallisticAmmoProviderComponent>(used, out var box) && !HasComp<GunComponent>(used))
        {
            fromBox = true;
        }

        if (round != null || fromBox)
        {
            if (GetRevolverCount(revolver) >= revolver.Capacity)
            {
                PopupSystem.PopupEntity(Loc.GetString("vg-gun-roulette-full"), user, user);
                return true;
            }

            if (fromBox)
            {
                var take = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), Transform(user).Coordinates, user);
                RaiseLocalEvent(used, take);
                UpdateAmmoCount(used);
                round = take.Ammo.Count > 0 ? take.Ammo[0].Entity : null;
            }

            if (round != null && _whitelistSystem.IsWhitelistPass(revolver.Whitelist, round.Value))
                loaded = TryRevolverInsert(ent, round.Value, null);
            else if (round != null && fromBox)
                TransformSystem.SetCoordinates(round.Value, Transform(user).Coordinates);
        }

        VgRussianSpin(ent, user, loaded);
        VgFirearmUpdateIcon(gun);
        return true;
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
    ///     vg13 pump(): the chambered shell is thrown out and the next one chambered. Here an unfired chambered shell
    ///     is still the first in the tube; a fired one waits in <see cref="VgSpentChamber"/>.
    /// </summary>
    private void VgFirearmPump(Entity<VgFirearmComponent> gun, Entity<BallisticAmmoProviderComponent> ballistic, EntityUid user)
    {
        if (Timing.CurTime < gun.Comp.NextPump)
            return;

        gun.Comp.NextPump = Timing.CurTime + VgPumpDelay;
        Audio.PlayPvs(gun.Comp.PumpSound, user);

        // The shell in the chamber, fired or not, is thrown out.
        if (Containers.TryGetContainer(gun, VgSpentChamber, out var chamber) && chamber.ContainedEntities.Count > 0)
        {
            var spent = chamber.ContainedEntities[0];
            Containers.Remove(spent, chamber);
            VgThrowCasing(spent, user);
        }
        else if (gun.Comp.Pumped && VgFirearmTakeRound(gun, user) is { } live)
        {
            VgThrowCasing(live, user);
        }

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
        if (vg.PumpedOverlay != null && _netManager.IsServer)
            Appearance.SetData(uid, VgFirearmVisuals.Pumped, false);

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
            if (count.Count == 0)
            {
                // vg13: spawn(automagdrop_delay_time), then only the same magazine, and only still in hand.
                Robust.Shared.Timing.Timer.Spawn(vg.AutoMagDropDelay, () =>
                {
                    if (Deleted(uid) || Deleted(user) || Transform(uid).ParentUid != user || GetMagazineEntity(uid) != magazine ||
                        !_slots.TryGetSlot(uid, MagazineSlot, out var now))
                    {
                        return;
                    }

                    if (_slots.TryEjectToHands(uid, now, user, true))
                        Audio.PlayPvs(vg.MagDropSound, user);
                    VgFirearmUpdateIcon((uid, vg));
                });
            }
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

        if (gun.Comp.CoverOpen && gun.Comp.CoverOpenState != null)
            state = gun.Comp.CoverOpenState;

        // vg13: "[initial(icon_state)][silenced ? "-silencer" : ""]..."
        if (TryComp<VgGunPartsComponent>(gun, out var parts) && parts is { HasSilencer: true, SilencerSuffix: not null })
            state += parts.SilencerSuffix;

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
