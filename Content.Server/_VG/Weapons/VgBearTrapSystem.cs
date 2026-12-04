using Content.Server._VG.Body;
using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Weapons;
using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Standing;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Weapons;

/// <summary>vg13 bear trap: see <see cref="VgBearTrapComponent"/>. Not ported: IEDs rigged under the pressure plate.</summary>
public sealed class VgBearTrapSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private StepTriggerSystem _stepTrigger = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgBodySystem _body = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";
    private static readonly ProtoId<ToolQualityPrototype> Prying = "Prying";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBearTrapComponent, MapInitEvent>((uid, comp, _) => SetArmed((uid, comp), comp.Armed));
        SubscribeLocalEvent<VgBearTrapComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgBearTrapComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgBearTrapComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBearTrapComponent, StepTriggerAttemptEvent>(OnStepAttempt);
        SubscribeLocalEvent<VgBearTrapComponent, StepTriggeredOnEvent>(OnStepped);
        SubscribeLocalEvent<VgBearTrapComponent, VgBearTrapPryDoAfterEvent>(OnPryDoAfter);
        SubscribeLocalEvent<VgBearTrapComponent, ComponentShutdown>((uid, comp, _) => Release((uid, comp)));
        SubscribeLocalEvent<VgBearTrappedComponent, UpdateCanMoveEvent>(OnTrappedUpdateCanMove);
        SubscribeLocalEvent<VgBearTrappedComponent, MoveEvent>(OnTrappedMove);
    }

    /// <summary>vg13 armed, with anchored following it, and the icon (beartrap0/1).</summary>
    private void SetArmed(Entity<VgBearTrapComponent> ent, bool armed)
    {
        ent.Comp.Armed = armed;
        _appearance.SetData(ent, VgBearTrapVisuals.Armed, armed);
        if (TryComp<Content.Shared.StepTrigger.Components.StepTriggerComponent>(ent, out var trigger)) // a bare trap component has none
            _stepTrigger.SetActive(ent, armed, trigger);
        UpdateAnchor(ent);
    }

    private void UpdateAnchor(Entity<VgBearTrapComponent> ent)
    {
        var xform = Transform(ent);
        var anchored = ent.Comp.Armed || ent.Comp.Trapped != null;
        if (anchored && !xform.Anchored && xform.GridUid != null)
            _transform.AnchorEntity((ent, xform));
        else if (!anchored && xform.Anchored)
            _transform.Unanchor(ent, xform);
    }

    private DamageSpecifier BruteDamage(float amount, string? zone, float sharp)
    {
        return new DamageSpecifier(_proto.Index(Brute), amount) { VgSharpness = sharp }.WithVgZone(zone);
    }

    /// <summary>vg13 pick_usable_organ(LIMB_LEFT_LEG, LIMB_RIGHT_LEG): a random usable leg, if any.</summary>
    private string? PickUsableLeg(EntityUid uid)
    {
        var legs = new List<string>();
        foreach (var id in new[] { VgLimbs.LeftLeg, VgLimbs.RightLeg })
        {
            if (_body.TryGetLimb(uid, id, out var limb) && limb.IsUsable)
                legs.Add(id);
        }
        return legs.Count > 0 ? _random.Pick(legs) : null;
    }

    private bool LimbUsable(EntityUid uid, string limb)
    {
        return _body.TryGetLimb(uid, limb, out var l) && l.IsUsable;
    }

    /// <summary>vg13 hostile bears, which a trap holds without legs being involved.</summary>
    private bool IsBear(EntityUid uid)
    {
        return MetaData(uid).EntityPrototype?.ID.StartsWith("MobBear") == true;
    }

    /// <summary>vg13 attack_self(): a human arms (or disarms) it and drops it, anchored.</summary>
    private void OnUseInHand(Entity<VgBearTrapComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<VgBodyComponent>(args.User) || !_blocker.CanInteract(args.User, ent)
            || _cuffs.IsCuffed(args.User))
            return;
        args.Handled = true;
        TryArm(ent, args.User);
    }

    public void TryArm(Entity<VgBearTrapComponent> ent, EntityUid user)
    {
        var armed = !ent.Comp.Armed;
        _popup.Self(user, Loc.GetString(armed ? "vg-beartrap-armed" : "vg-beartrap-disarmed", ("trap", ent.Owner)), null,
            Content.Shared.Popups.PopupType.Small);
        _audio.PlayPvs(ent.Comp.ArmSound, user);
        _hands.TryDrop(user, ent.Owner, checkActionBlocker: false);
        SetArmed(ent, armed);
    }

    /// <summary>vg13 attack_hand(): an armed trap crushes the hand; a trap holding someone is pried at.</summary>
    private void OnInteractHand(Entity<VgBearTrapComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !HasComp<VgBodyComponent>(args.User))
            return;
        if (ent.Comp.Armed)
        {
            args.Handled = true;
            CrushHand(ent, args.User);
        }
        else if (ent.Comp.Trapped != null)
        {
            args.Handled = true;
            TryPry(ent, args.User, false);
        }
    }

    private void CrushHand(Entity<VgBearTrapComponent> ent, EntityUid user)
    {
        var hand = ActiveHandLimb(user);
        if (hand == null)
            return;

        _popup.Visible(user, Loc.GetString("vg-beartrap-crush-others", ("user", user), ("trap", ent.Owner)),
            Loc.GetString("vg-beartrap-crush-self", ("trap", ent.Owner)), null);
        _audio.PlayPvs(ent.Comp.SnapSound, ent);
        _body.AudibleScream(user);
        _damageable.TryChangeDamage(user, BruteDamage(15, hand, 15), true, origin: ent);
        SetArmed(ent, false);
    }

    /// <summary>vg13 get_active_hand_organ(): the limb holding the active hand, if usable.</summary>
    private string? ActiveHandLimb(EntityUid user)
    {
        if (!TryComp<HandsComponent>(user, out var hands) || !_hands.TryGetHand((user, hands), hands.ActiveHandId, out var hand)
            || !TryComp<VgBodyComponent>(user, out var body))
            return null;
        foreach (var (id, limb) in body.Limbs)
        {
            if (limb.Grasp == hand.Value.Location && limb.IsUsable)
                return id;
        }
        return null;
    }

    private void OnInteractUsing(Entity<VgBearTrapComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        // vg13: a crowbar pries it off whoever it holds.
        if (ent.Comp.Trapped != null && _tool.HasQuality(args.Used, Prying))
        {
            TryPry(ent, args.User, true, args.Used);
            return;
        }

        // vg13: anything else carefully sets it off.
        _popup.Self(args.User, Loc.GetString("vg-beartrap-set-off", ("item", args.Used)), null,
            Content.Shared.Popups.PopupType.Small);
        _audio.PlayPvs(ent.Comp.SnapSound, ent);
        SetArmed(ent, false);
    }

    /// <summary>Starts prying the trap off whoever it holds, by hand or with a crowbar.</summary>
    public void TryPry(Entity<VgBearTrapComponent> ent, EntityUid user, bool crowbar, EntityUid? tool = null)
    {
        if (ent.Comp.Trapped is not { } victim)
            return;

        // vg13: with the caught leg gone, the trap comes off at once.
        if (ent.Comp.TrappedLimb is { } leg && !LimbUsable(victim, leg))
        {
            if (crowbar)
                _popup.Self(user, Loc.GetString("vg-beartrap-crowbar-no-leg"), null, Content.Shared.Popups.PopupType.Small);
            else
                _popup.Self(victim, Loc.GetString("vg-beartrap-slip-out"), null);
            Release(ent);
            return;
        }

        if (crowbar)
        {
            _popup.Self(user, Loc.GetString("vg-beartrap-crowbar-start", ("victim", victim)), null,
                Content.Shared.Popups.PopupType.Small);
        }
        else
        {
            _popup.Visible(user, Loc.GetString("vg-beartrap-pry-others", ("user", user), ("trap", ent.Owner), ("victim", victim)),
                Loc.GetString("vg-beartrap-pry-self", ("trap", ent.Owner)), null, Content.Shared.Popups.PopupType.Small);
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(crowbar ? 3 : 4),
            new VgBearTrapPryDoAfterEvent(crowbar), ent, ent, tool)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnPryDoAfter(Entity<VgBearTrapComponent> ent, ref VgBearTrapPryDoAfterEvent args)
    {
        if (args.Handled || ent.Comp.Trapped is not { } victim)
            return;
        args.Handled = true;
        var user = args.User;

        if (args.Crowbar)
        {
            if (args.Cancelled)
                return;
            _popup.Self(user, Loc.GetString("vg-beartrap-crowbar-done", ("tool", args.Used ?? ent.Owner)), null,
                Content.Shared.Popups.PopupType.Small);
            Release(ent);
            return;
        }

        // vg13: do_after(40) && prob(60); an interrupted try counts as a failure.
        if (!args.Cancelled && _random.Prob(0.6f))
        {
            _popup.Visible(user, Loc.GetString("vg-beartrap-pry-success-others", ("user", user), ("trap", ent.Owner), ("victim", victim)),
                Loc.GetString("vg-beartrap-pry-success-self", ("trap", ent.Owner)), null, Content.Shared.Popups.PopupType.Small);
            _audio.PlayPvs(ent.Comp.ArmSound, user);
            Release(ent);
            return;
        }

        _popup.Visible(user, Loc.GetString("vg-beartrap-pry-fail-others", ("user", user), ("trap", ent.Owner), ("victim", victim)),
            Loc.GetString("vg-beartrap-pry-fail-self", ("trap", ent.Owner), ("victim", victim)), null);
        if (ent.Comp.TrappedLimb is { } leg)
        {
            _body.AudibleScream(victim);
            _damageable.TryChangeDamage(victim, BruteDamage(5, leg, 0), true, origin: ent);
        }
        else
        {
            _damageable.TryChangeDamage(victim, BruteDamage(5, null, 0), true, origin: ent);
        }
    }

    private void OnStepAttempt(Entity<VgBearTrapComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = true;
    }

    /// <summary>vg13 Crossed(): mobs on foot step on it; a running human or a bear is caught, other animals hurt.</summary>
    private void OnStepped(Entity<VgBearTrapComponent> ent, ref StepTriggeredOnEvent args)
    {
        var mob = args.Tripper;
        if (!ent.Comp.Armed || !HasComp<MobStateComponent>(mob) || _standing.IsDown(mob))
            return;

        if (HasComp<VgBodyComponent>(mob))
        {
            _popup.Visible(mob, Loc.GetString("vg-beartrap-step-others", ("mob", mob), ("trap", ent.Owner)),
                Loc.GetString("vg-beartrap-step-self", ("trap", ent.Owner)), null);
            if (TryComp<InputMoverComponent>(mob, out var mover) && mover.Sprinting)
                Trap(ent, mob);
        }
        else if (IsBear(mob))
        {
            Trap(ent, mob);
        }
        else
        {
            _popup.Visible(mob, Loc.GetString("vg-beartrap-step-others", ("mob", mob), ("trap", ent.Owner)),
                Loc.GetString("vg-beartrap-step-self", ("trap", ent.Owner)), null);
            SetArmed(ent, false);
            _damageable.TryChangeDamage(mob, BruteDamage(20, null, 0), true, origin: ent);
        }
    }

    /// <summary>vg13 beartrap_act(): catches a leg (a human without one isn't caught) and holds the mob.</summary>
    public bool Trap(Entity<VgBearTrapComponent> ent, EntityUid mob)
    {
        string? leg = null;
        if (HasComp<VgBodyComponent>(mob))
        {
            leg = PickUsableLeg(mob);
            if (leg == null)
                return false;
        }

        ent.Comp.Trapped = mob;
        ent.Comp.TrappedLimb = leg;
        SetArmed(ent, false);
        _audio.PlayPvs(ent.Comp.SnapSound, ent);
        EnsureComp<VgBearTrappedComponent>(mob).Trap = ent;
        _blocker.UpdateCanMove(mob);

        if (leg != null)
        {
            _body.AudibleScream(mob);
            _damageable.TryChangeDamage(mob, BruteDamage(15, leg, 25), true, origin: ent);
            if (!LimbUsable(mob, leg))
            {
                _popup.Self(mob, Loc.GetString("vg-beartrap-slip-out"), null);
                Release(ent);
            }
        }
        return true;
    }

    /// <summary>vg13 unlock_atom(): lets go of whoever it holds.</summary>
    public void Release(Entity<VgBearTrapComponent> ent)
    {
        if (ent.Comp.Trapped is not { } mob)
            return;
        ent.Comp.Trapped = null;
        ent.Comp.TrappedLimb = null;
        if (!TerminatingOrDeleted(mob))
        {
            RemComp<VgBearTrappedComponent>(mob);
            _blocker.UpdateCanMove(mob);
        }
        if (!TerminatingOrDeleted(ent))
            UpdateAnchor(ent);
    }

    private void OnTrappedUpdateCanMove(Entity<VgBearTrappedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    /// <summary>vg13 forcefully_remove(): dragged or thrown off the trap, the leg is torn as it lets go.</summary>
    private void OnTrappedMove(Entity<VgBearTrappedComponent> ent, ref MoveEvent args)
    {
        if (!TryComp<VgBearTrapComponent>(ent.Comp.Trap, out var trap) || trap.Trapped != ent.Owner)
            return;
        var trapXform = Transform(ent.Comp.Trap);
        if (args.NewPosition.EntityId == trapXform.ParentUid
            && _transform.GetGridTilePositionOrDefault(ent.Owner) == _transform.GetGridTilePositionOrDefault(ent.Comp.Trap))
            return;

        if (HasComp<VgBodyComponent>(ent))
        {
            _audio.PlayPvs(trap.SnapSound, ent);
            _body.AudibleScream(ent);
            if (PickUsableLeg(ent) is { } leg)
                _damageable.TryChangeDamage(ent.Owner, BruteDamage(30, leg, 50), true, origin: ent.Comp.Trap);
        }
        _popup.Visible(ent.Comp.Trap, Loc.GetString("vg-beartrap-torn-off", ("mob", ent.Owner)), null, null);
        Release((ent.Comp.Trap, trap));
    }
}
