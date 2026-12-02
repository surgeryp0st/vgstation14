using System.Numerics;
using Content.Shared._VG.Popups;
using Content.Shared.Buckle.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 gun mode (code/modules/projectiles/targeting.dm): with it on, clicking someone with a gun, or near the line
///     to where you clicked, aims at them instead of firing. They're warned and get two seconds; after that, if they
///     do what the aimer hasn't allowed (move, run, use items: the gun mode buttons), the gun fires by reflex, at most
///     every 1.5 s. Clicking them again fires normally. An automatic gun holds up to five people. Using the gun in hand
///     lowers it; dropping it or putting it away stops aiming.
/// </summary>
public sealed partial class VgAimSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>
    ///     vg13: Targeted() gives two seconds to stop; a reflex shot holds off the next for 1.5.
    /// </summary>
    public static readonly TimeSpan LockOnTime = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ReflexDelay = TimeSpan.FromSeconds(1.5);
    private const int MaxTargets = 5;

    private static readonly SoundSpecifier TargetOn = new SoundPathSpecifier("/Audio/_VG/weapons/TargetOn.ogg");
    private static readonly SoundSpecifier TargetOff = new SoundPathSpecifier("/Audio/_VG/weapons/TargetOff.ogg");

    private readonly HashSet<EntityUid> _near = new();
    private bool _reflexShot;

    /// <summary>
    ///     A gun is firing by reflex right now (it isn't the gunman clicking).
    /// </summary>
    public bool ReflexShot => _reflexShot;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<VgToggleAimSettingEvent>(OnToggleSetting);
        SubscribeLocalEvent<VgGunComponent, UseInHandEvent>(OnUseInHand, before: new[] { typeof(SharedGunSystem) });
        SubscribeLocalEvent<VgGunComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<VgGunComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgGunComponent, ComponentShutdown>(OnGunShutdown);
        SubscribeLocalEvent<VgHeldUpComponent, ComponentShutdown>(OnHeldUpShutdown);
    }

    #region Settings

    private void OnToggleSetting(VgToggleAimSettingEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user)
            ToggleSetting(user, ev.Setting);
    }

    /// <summary>
    ///     vg13 ToggleGunMode() and AllowTarget*(): flips one of the gun mode buttons.
    /// </summary>
    public void ToggleSetting(EntityUid user, VgAimSetting setting)
    {
        if (!TryComp<VgIntentComponent>(user, out var comp))
            return;

        string message;
        switch (setting)
        {
            case VgAimSetting.GunMode:
                comp.GunMode = !comp.GunMode;
                message = comp.GunMode ? "vg-aim-gun-mode-on" : "vg-aim-gun-mode-off";
                if (!comp.GunMode)
                    StopAllAims(user);
                break;
            case VgAimSetting.TargetCanMove:
                comp.TargetCanMove = !comp.TargetCanMove;
                if (!comp.TargetCanMove)
                    comp.TargetCanRun = false;
                message = comp.TargetCanMove ? "vg-aim-can-move" : "vg-aim-cant-move";
                TellTargets(user, comp.TargetCanMove ? "vg-aim-target-may-walk" : "vg-aim-target-no-moving");
                break;
            case VgAimSetting.TargetCanRun:
                if (!comp.TargetCanMove)
                    return;
                comp.TargetCanRun = !comp.TargetCanRun;
                message = comp.TargetCanRun ? "vg-aim-can-run" : "vg-aim-cant-run";
                TellTargets(user, comp.TargetCanRun ? "vg-aim-target-may-run" : "vg-aim-target-no-running");
                break;
            case VgAimSetting.TargetCanClick:
                comp.TargetCanClick = !comp.TargetCanClick;
                message = comp.TargetCanClick ? "vg-aim-can-click" : "vg-aim-cant-click";
                TellTargets(user, comp.TargetCanClick ? "vg-aim-target-may-click" : "vg-aim-target-no-clicking");
                break;
            default:
                return;
        }

        Dirty(user, comp);
        _vgPopup.Self(user, Loc.GetString(message), user, Content.Shared.Popups.PopupType.Small);
    }

    /// <summary>
    ///     vg13 AllowTarget*(): a changed rule is announced to everyone held up, and holds off reflex shots briefly.
    /// </summary>
    private void TellTargets(EntityUid user, string message)
    {
        foreach (var gun in HeldGuns(user))
        {
            gun.Comp.LockTime = _timing.CurTime + TimeSpan.FromSeconds(0.5);
            Dirty(gun);
            foreach (var target in gun.Comp.Targets)
            {
                _vgPopup.Self(target, Loc.GetString(message), user);
            }
        }
    }

    #endregion

    #region Aiming

    /// <summary>
    ///     vg13 afterattack() in gun mode, from SS14's shot attempt: whether to aim (or hold fire) rather than shoot.
    ///     True cancels the shot.
    /// </summary>
    public bool TryAim(EntityUid user, EntityUid gunUid, EntityUid? clicked, EntityCoordinates where)
    {
        if (_reflexShot || !TryComp<VgIntentComponent>(user, out var settings) || !settings.GunMode ||
            !TryComp<VgGunComponent>(gunUid, out var gun))
        {
            return false;
        }

        // Clicking someone already held up fires.
        if (clicked is { } direct && gun.Targets.Contains(direct))
            return false;

        if (clicked is { } mob && mob != user && HasComp<MobStateComponent>(mob))
        {
            Aim((gunUid, gun), user, mob);
            return true;
        }

        // vg13 GunTrace(): anyone on, or next to, the line to where you clicked.
        if (Trace(user, where) is not { } traced)
            return false;

        if (!gun.Targets.Contains(traced))
            Aim((gunUid, gun), user, traced);

        // Someone already held up is near the line: vg13 neither aims nor fires.
        return true;
    }

    /// <summary>
    ///     vg13 GunTrace(): walking the tiles from the shooter to the clicked tile, the first mob on one of them or next
    ///     to it, in sight of the shooter.
    /// </summary>
    private EntityUid? Trace(EntityUid user, EntityCoordinates where)
    {
        var from = _transform.GetMapCoordinates(user);
        var to = _transform.ToMapCoordinates(where);
        if (from.MapId != to.MapId)
            return null;

        var delta = to.Position - from.Position;
        var steps = (int) MathF.Ceiling(delta.Length());
        for (var i = 1; i <= steps; i++)
        {
            var point = from.Position + delta * (i / (float) steps);
            _near.Clear();
            _lookup.GetEntitiesInRange(from.MapId, point, 1.45f, _near, LookupFlags.Dynamic);
            EntityUid? best = null;
            var bestDistance = float.MaxValue;
            foreach (var other in _near)
            {
                if (other == user || !HasComp<MobStateComponent>(other))
                    continue;

                var otherPos = _transform.GetMapCoordinates(other);
                if (!_examine.InRangeUnOccluded(from, otherPos, ExamineSystemShared.ExamineRange, null))
                    continue;

                var distance = (otherPos.Position - point).Length();
                if (distance < bestDistance)
                {
                    best = other;
                    bestDistance = distance;
                }
            }

            if (best != null)
                return best;
        }

        return null;
    }

    /// <summary>
    ///     vg13 Aim(): turning a non-automatic gun on someone new lets go of whoever it held.
    /// </summary>
    private void Aim(Entity<VgGunComponent> gun, EntityUid user, EntityUid target)
    {
        if (gun.Comp.Targets.Contains(target))
            return;

        var identityUser = Identity.Entity(user, EntityManager);
        var identityTarget = Identity.Entity(target, EntityManager);
        if (gun.Comp.Targets.Count > 0 && !gun.Comp.Automatic)
        {
            StopAim(gun);
            _vgPopup.Visible(user, Loc.GetString("vg-aim-turns", ("user", identityUser), ("gun", gun.Owner), ("target", identityTarget)),
                null, user);
        }
        else if (gun.Comp.Targets.Count >= MaxTargets)
        {
            _vgPopup.Self(user, Loc.GetString("vg-aim-too-many"), user);
            return;
        }
        else
        {
            _vgPopup.Visible(user, Loc.GetString("vg-aim-aims", ("user", identityUser), ("gun", gun.Owner), ("target", identityTarget)),
                null, user);
        }

        Targeted(gun, user, target);
    }

    /// <summary>
    ///     vg13 Targeted(): the lock-on, its sound and overlay, and the warning to the target.
    /// </summary>
    private void Targeted(Entity<VgGunComponent> gun, EntityUid user, EntityUid target)
    {
        gun.Comp.Targets.Add(target);
        gun.Comp.LockTime = _timing.CurTime + LockOnTime;
        Dirty(gun);

        var heldUp = EnsureComp<VgHeldUpComponent>(target);
        if (!heldUp.Guns.Contains(gun))
            heldUp.Guns.Add(gun);
        if (heldUp.Guns.Count == 1)
            heldUp.LockedAt = _timing.CurTime + LockOnTime;
        Dirty(target, heldUp);

        _audio.PlayPredicted(TargetOn, target, user);

        if (!TryComp<VgIntentComponent>(user, out var settings))
            return;

        var rules = new List<string>();
        if (!settings.TargetCanClick)
            rules.Add(Loc.GetString("vg-aim-rule-clicking"));
        if (!settings.TargetCanMove)
            rules.Add(Loc.GetString("vg-aim-rule-moving"));
        else if (!settings.TargetCanRun)
            rules.Add(Loc.GetString("vg-aim-rule-running"));

        _vgPopup.Self(target, Loc.GetString("vg-aim-targeted", ("rules", string.Join(" ", rules))), user);
    }

    /// <summary>
    ///     vg13 NotTargeted(): lets one person go.
    /// </summary>
    public void NotTargeted(Entity<VgGunComponent> gun, EntityUid target)
    {
        if (!gun.Comp.Targets.Remove(target))
            return;
        Dirty(gun);

        if (TryComp<VgHeldUpComponent>(target, out var heldUp))
        {
            heldUp.Guns.Remove(gun);
            if (heldUp.Guns.Count == 0)
                RemComp<VgHeldUpComponent>(target);
            else
                Dirty(target, heldUp);
        }

        if (_net.IsServer && !TerminatingOrDeleted(target))
            _audio.PlayPvs(TargetOff, target);
    }

    /// <summary>
    ///     vg13 stop_aim(): lets everyone go.
    /// </summary>
    public void StopAim(Entity<VgGunComponent> gun)
    {
        foreach (var target in gun.Comp.Targets.ToArray())
        {
            NotTargeted(gun, target);
        }
    }

    private void StopAllAims(EntityUid user)
    {
        foreach (var gun in HeldGuns(user))
        {
            StopAim(gun);
        }
    }

    private IEnumerable<Entity<VgGunComponent>> HeldGuns(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp<VgGunComponent>(held, out var gun))
                yield return (held, gun);
        }
    }

    private void OnUseInHand(Entity<VgGunComponent> gun, ref UseInHandEvent args)
    {
        // vg13 attack_self(): lowers the aim, if it's up.
        if (args.Handled || gun.Comp.Targets.Count == 0)
            return;

        StopAim(gun);
        _vgPopup.Visible(args.User, Loc.GetString("vg-aim-lowers", ("user", Identity.Entity(args.User, EntityManager)), ("gun", gun.Owner)),
            null, args.User, Content.Shared.Popups.PopupType.Small);
        args.Handled = true;
    }

    private void OnUnequippedHand(Entity<VgGunComponent> gun, ref GotUnequippedHandEvent args)
    {
        StopAim(gun);
    }

    private void OnGunShutdown(Entity<VgGunComponent> gun, ref ComponentShutdown args)
    {
        foreach (var target in gun.Comp.Targets)
        {
            if (TryComp<VgHeldUpComponent>(target, out var heldUp))
                heldUp.Guns.Remove(gun);
        }
    }

    private void OnHeldUpShutdown(Entity<VgHeldUpComponent> ent, ref ComponentShutdown args)
    {
        foreach (var gunUid in ent.Comp.Guns)
        {
            if (TryComp<VgGunComponent>(gunUid, out var gun) && gun.Targets.Remove(ent))
                Dirty(gunUid, gun);
        }
    }

    private void OnGetVerbs(Entity<VgGunComponent> gun, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_hands.IsHolding(args.User, gun))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-aim-verb-firerate"),
            Act = () =>
            {
                gun.Comp.KeepFiring = !gun.Comp.KeepFiring;
                Dirty(gun);
                _vgPopup.Self(user, Loc.GetString(gun.Comp.KeepFiring ? "vg-aim-firerate-continue" : "vg-aim-firerate-once"), user,
                    Content.Shared.Popups.PopupType.Small);
            },
        });

        if (gun.Comp.Targets.Count > 0)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-aim-verb-lower"),
                Act = () =>
                {
                    StopAim(gun);
                    _vgPopup.Visible(user, Loc.GetString("vg-aim-lowers", ("user", Identity.Entity(user, EntityManager)), ("gun", gun.Owner)),
                        null, user, Content.Shared.Popups.PopupType.Small);
                },
            });
        }
    }

    #endregion

    #region Reflex fire

    /// <summary>
    ///     vg13 TargetActed()/TargetMoved(): someone held up did something; each gun on them whose aimer forbids it fires
    ///     by reflex. Server-side.
    /// </summary>
    public void TargetActed(EntityUid target, VgHeldUpAction action)
    {
        if (_net.IsClient || !TryComp<VgHeldUpComponent>(target, out var heldUp))
            return;

        var now = _timing.CurTime;
        foreach (var gunUid in heldUp.Guns.ToArray())
        {
            if (!TryComp<VgGunComponent>(gunUid, out var gun) || now <= gun.LockTime)
                continue;

            var gunman = Transform(gunUid).ParentUid;
            if (gunman == target)
                continue;

            // vg13: the gun has to be in the aimer's active hand.
            if (!TryComp<VgIntentComponent>(gunman, out var settings) || _hands.GetActiveItem(gunman) != gunUid)
            {
                StopAim((gunUid, gun));
                continue;
            }

            if (action == VgHeldUpAction.Clicked && settings.TargetCanClick)
                continue;
            if (action is VgHeldUpAction.Walked or VgHeldUpAction.Ran && settings.TargetCanMove &&
                (settings.TargetCanRun || action == VgHeldUpAction.Walked))
            {
                continue;
            }

            gun.LockTime = now + ReflexDelay;
            Dirty(gunUid, gun);
            ReflexFire(gunman, (gunUid, gun), target);
        }
    }

    private void ReflexFire(EntityUid gunman, Entity<VgGunComponent> gun, EntityUid target)
    {
        if (!TryComp<GunComponent>(gun, out var gunComp))
            return;

        var gunmanPos = _transform.GetWorldPosition(gunman);
        var targetPos = _transform.GetWorldPosition(target);
        _transform.SetWorldRotation(gunman, (targetPos - gunmanPos).ToWorldAngle());

        _reflexShot = true;
        try
        {
            if (_gun.AttemptShoot(gunman, (gun.Owner, gunComp), Transform(target).Coordinates, target))
            {
                _vgPopup.Visible(gunman, Loc.GetString("vg-aim-reflex", ("user", Identity.Entity(gunman, EntityManager)), ("gun", gun.Owner)),
                    Loc.GetString("vg-aim-reflex-self", ("gun", gun.Owner)), null);
            }
        }
        finally
        {
            _reflexShot = false;
        }

        // vg13 firerate 0: one shot, then the aim drops.
        if (!gun.Comp.KeepFiring)
            NotTargeted(gun, target);
    }

    /// <summary>
    ///     A held-up mob riding something that moved: vg13 counts relaymove() as running.
    /// </summary>
    public void RidersMoved(EntityUid strap)
    {
        if (!TryComp<StrapComponent>(strap, out var comp))
            return;

        foreach (var rider in comp.BuckledEntities)
        {
            TargetActed(rider, VgHeldUpAction.Ran);
        }
    }

    #endregion
}
