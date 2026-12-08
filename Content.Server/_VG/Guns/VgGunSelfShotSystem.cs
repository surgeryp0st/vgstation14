using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Guns;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Guns;

/// <summary>
///     vg13 gun attack() on yourself. Any gun, aimed at your own mouth: four seconds with it in your mouth, then the
///     trigger; a round that does damage does two and a half times it to the head and kills. The Russian revolver
///     (guns/projectile/revolver.dm), aimed at your head or mouth: the chamber under the hammer decides.
/// </summary>
public sealed class VgGunSelfShotSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgProjectileSystem _projectile = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(4);

    private static readonly SoundSpecifier SuicideSound = new SoundCollectionSpecifier("VgGunSuicide", AudioParams.Default.WithVolume(-8));

    /// <summary>
    ///     vg13 mouthshoot: guns someone is about to pull the trigger of.
    /// </summary>
    private readonly HashSet<EntityUid> _busy = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgFirearmComponent, VgGunSelfShotAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<VgFirearmComponent, VgGunSelfShotDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<VgFirearmComponent, EntityTerminatingEvent>((uid, _, _) => _busy.Remove(uid));
    }

    private void OnAttempt(Entity<VgFirearmComponent> gun, ref VgGunSelfShotAttemptEvent args)
    {
        var user = args.User;
        var zone = _combat.GetZone(user);
        var name = Identity.Entity(user, EntityManager);
        string message;

        if (gun.Comp.SpinOnUse)
        {
            // The Russian revolver never just shoots its holder.
            args.Handled = true;
            if (_busy.Contains(gun))
            {
                _popup.Self(user, Loc.GetString("vg-gun-roulette-already"), null);
                return;
            }

            if (zone != VgLimbs.Head && zone != VgLimbs.Mouth)
            {
                _popup.Self(user, Loc.GetString("vg-gun-roulette-aim"), null);
                return;
            }

            message = Loc.GetString(zone == VgLimbs.Head ? "vg-gun-roulette-head" : "vg-gun-roulette-mouth", ("user", name), ("gun", gun.Owner));
        }
        else
        {
            if (zone != VgLimbs.Mouth || _busy.Contains(gun))
                return;

            args.Handled = true;
            message = Loc.GetString("vg-gun-mouth-start", ("user", name));
        }

        _popup.Visible(user, message, message, null);
        var doAfter = new DoAfterArgs(EntityManager, user, Delay, new VgGunSelfShotDoAfterEvent(), gun, user, gun)
        {
            BreakOnMove = true,
            BreakOnHandChange = true,
            BreakOnDropItem = true,
            NeedHand = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _busy.Add(gun);
    }

    private void OnDoAfter(Entity<VgFirearmComponent> gun, ref VgGunSelfShotDoAfterEvent args)
    {
        _busy.Remove(gun);
        var user = args.User;
        var name = Identity.Entity(user, EntityManager);
        var russian = gun.Comp.SpinOnUse;

        if (args.Cancelled)
        {
            var quit = Loc.GetString(russian ? "vg-gun-roulette-chicken" : "vg-gun-mouth-cancel", ("user", name));
            _popup.Visible(user, quit, quit, null);
            return;
        }

        if (args.Handled || !TryComp<GunComponent>(gun, out var gunComp))
            return;

        args.Handled = true;

        // process_chambered(): whatever is under the hammer.
        var take = new TakeAmmoEvent(1, new List<(EntityUid? Entity, IShootable Shootable)>(), Transform(user).Coordinates, user);
        RaiseLocalEvent(gun, take);
        _gun.VgFirearmRefreshIcon(gun);

        VgProjectilePrototype? shot = null;
        var fired = false;
        foreach (var (ammo, _) in take.Ammo)
        {
            if (ammo is not { } round)
                continue;

            if (TryComp<CartridgeAmmoComponent>(round, out var cartridge))
            {
                if (cartridge.Spent)
                    continue;

                fired = true;
                shot = Stats(cartridge.Prototype);
                _gun.VgSpendCartridge(gun, (round, cartridge));
            }
            else
            {
                fired = true;
                shot = _projectile.GetProjectile(round);
                QueueDel(round);
            }
        }

        if (!fired)
        {
            // click_empty()
            if (russian)
            {
                var click = Loc.GetString("vg-gun-click");
                _popup.Visible(user, click, click, null);
            }
            else
            {
                _popup.Visible(user, Loc.GetString("vg-gun-click-click"), Loc.GetString("vg-gun-click"), null);
            }

            _audio.PlayPvs(gunComp.SoundEmpty, user);
            return;
        }

        _audio.PlayPvs(gunComp.SoundGunshotModified, user);
        var harmless = shot == null || shot.Damage <= 0;

        if (russian)
        {
            _popup.Visible(user, Loc.GetString("vg-gun-roulette-fires-self", ("user", name), ("gun", gun.Owner)),
                Loc.GetString("vg-gun-roulette-fires-you", ("gun", gun.Owner)), null);

            // "You are dead, dead, dead."
            if (!harmless && _proto.TryIndex<Content.Shared.Damage.Prototypes.DamageTypePrototype>("Brute", out var brute))
            {
                var damage = new Content.Shared.Damage.DamageSpecifier(brute, 300).WithVgZone(VgLimbs.Head);
                _damageable.TryChangeDamage(user, damage, true, origin: user);
            }

            return;
        }

        var pulls = Loc.GetString("vg-gun-mouth-trigger", ("user", name));
        _popup.Visible(user, pulls, pulls, null);

        // on_hit()
        if (shot != null)
            _projectile.ApplyEffects(user, shot);

        if (harmless)
        {
            _popup.Self(user, Loc.GetString("vg-gun-mouth-ow"), null);
            _status.AdjustHalloss(user, 110);
            return;
        }

        _damageable.TryChangeDamage(user, (_projectile.Damage(shot!) * 2.5f).WithVgZone(VgLimbs.Head), true, origin: user);
        _mobState.ChangeMobState(user, MobState.Dead);
        _audio.PlayPvs(SuicideSound, gun);
    }

    private VgProjectilePrototype? Stats(EntProtoId proto)
    {
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(proto, includeSelf: true))
        {
            if (_proto.TryIndex<VgProjectilePrototype>(parent.ID, out var found))
                return found;
        }

        return null;
    }
}
