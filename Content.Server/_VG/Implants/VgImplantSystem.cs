using System.Linq;
using Content.Server.Administration;
using Content.Shared._VG.Body;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Implants;
using Content.Shared._VG.Popups;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Interaction.Events;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Implants;

/// <summary>
///     vg13 implants: emote triggers, breaking when taken out (makeunusable), melting (meltdown), and what each kind of
///     implant does (in the other parts of this class).
/// </summary>
public sealed partial class VgImplantSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private Content.Shared.Containers.ItemSlots.ItemSlotsSystem _itemSlots = default!;
    [Dependency] private Content.Shared._VG.Chat.SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>
    ///     vg13 <c>spawn(20) malfunction--</c>.
    /// </summary>
    private static readonly TimeSpan TemporaryMalfunction = TimeSpan.FromSeconds(2);

    private readonly Dictionary<EntityUid, TimeSpan> _malfunctioning = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgImplantComponent, ImplantImplantedEvent>(OnImplanted);
        SubscribeLocalEvent<VgImplantComponent, ImplantRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<VgImplantComponent, EmpPulseEvent>(OnEmp);

        SubscribeLocalEvent<VgEmoteTriggerComponent, MapInitEvent>(OnEmoteTriggerMapInit);
        SubscribeLocalEvent<VgEmoteTriggerComponent, ImplantImplantedEvent>(OnEmoteTriggerImplanted);
        SubscribeLocalEvent<VgEmoteTriggerComponent, ImplantRemovedEvent>(OnEmoteTriggerRemoved);
        SubscribeLocalEvent<VgEmoteTriggerComponent, VgActivateImplantEvent>(OnActivateButton);
        SubscribeLocalEvent<ImplantedComponent, VgEmoteEvent>(OnHostEmote);
        SubscribeLocalEvent<ImplantedComponent, EmoteEvent>(OnHostSs14Emote);

        SubscribeLocalEvent<VgImplantPadComponent, UseInHandEvent>(OnPadUse);

        InitializeTypes();
    }

    /// <summary>
    ///     vg13 implantpad/attack_self(): the "Implant Mini-Computer" reads out the implant in its case.
    /// </summary>
    private void OnPadUse(Entity<VgImplantPadComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        string body;
        if (_itemSlots.GetItemOrNull(ent.Owner, VgImplantPadComponent.SlotId) is not { } implantCase)
            body = Loc.GetString("vg-implant-pad-no-case");
        else if (_itemSlots.GetItemOrNull(implantCase, VgImplantCaseComponent.SlotId) is not { } implant)
            body = Loc.GetString("vg-implant-pad-empty-case");
        else
            body = Loc.GetString(CompOrNull<VgImplantComponent>(implant)?.Data ?? "vg-implant-data-none");

        _chatLines.ToOne(args.User, Loc.GetString("vg-implant-pad-header") + "\n" + body, ChatChannel.Visual, ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_malfunctioning.Count > 0)
        {
            var now = _timing.CurTime;
            foreach (var (uid, until) in _malfunctioning.ToList())
            {
                if (now < until)
                    continue;

                _malfunctioning.Remove(uid);
                if (TryComp<VgImplantComponent>(uid, out var implant) &&
                    implant.Malfunction == VgImplantMalfunction.Temporary)
                {
                    implant.Malfunction = VgImplantMalfunction.None;
                    Dirty(uid, implant);
                }
            }
        }

        UpdatePax();
    }

    public static EntityUid? Host(EntityUid implant, IEntityManager entMan)
    {
        return entMan.GetComponentOrNull<SubdermalImplantComponent>(implant)?.ImplantedEntity;
    }

    private EntityUid? Host(EntityUid implant)
    {
        return CompOrNull<SubdermalImplantComponent>(implant)?.ImplantedEntity;
    }

    private void OnImplanted(Entity<VgImplantComponent> ent, ref ImplantImplantedEvent args)
    {
        if (ent.Comp.ImplantedMessage is { } message)
            _vgPopup.Self(args.Implanted, Loc.GetString(message), null, Content.Shared.Popups.PopupType.Medium);
    }

    /// <summary>
    ///     vg13 handle_removal(): most implants break (makeunusable) or die (the pax implant) when they come out.
    /// </summary>
    private void OnRemoved(Entity<VgImplantComponent> ent, ref ImplantRemovedEvent args)
    {
        _malfunctioning.Remove(ent);
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.DenatureOnRemoval)
        {
            Denature(ent);
            return;
        }

        if (ent.Comp.BreakOnRemoval > 0 && _random.Prob(ent.Comp.BreakOnRemoval / 100f))
            MakeUnusable(ent);
    }

    /// <summary>
    ///     vg13 emp_act(): SS14's EMPs count as vg13's strong ones (severity 1); an implant already malfunctioning shrugs
    ///     them off.
    /// </summary>
    private void OnEmp(Entity<VgImplantComponent> ent, ref EmpPulseEvent args)
    {
        if (ent.Comp.Malfunction != VgImplantMalfunction.None || Host(ent) == null)
            return;

        var ev = new VgImplantEmpEvent();
        RaiseLocalEvent(ent, ref ev);
        if (ev.Handled || ent.Comp.EmpMeltdown <= 0)
            return;

        // vg13 tracking implant: melts, or goes quiet for 5 to 15 minutes.
        if (_random.Prob(ent.Comp.EmpMeltdown / 100f))
        {
            Meltdown(ent);
            return;
        }

        StartMalfunction(ent, TimeSpan.FromMinutes(_random.NextDouble(5, 15)));
    }

    private void StartMalfunction(Entity<VgImplantComponent> ent, TimeSpan? duration = null)
    {
        ent.Comp.Malfunction = VgImplantMalfunction.Temporary;
        Dirty(ent);
        _malfunctioning[ent] = _timing.CurTime + (duration ?? TemporaryMalfunction);
    }

    public static bool Works(VgImplantComponent? implant)
    {
        return implant?.Malfunction != VgImplantMalfunction.Permanent;
    }

    /// <summary>
    ///     vg13 makeunusable(): fizzles and sparks, and is a melted implant from now on.
    /// </summary>
    public void MakeUnusable(Entity<VgImplantComponent> ent)
    {
        _vgPopup.Visible(ent, Loc.GetString("vg-implant-fizzles", ("implant", ent.Owner)), null, null);
        var name = Loc.GetString("vg-implant-melted-name", ("name", Name(ent)));
        Melt(ent, name, Loc.GetString("vg-implant-melted-desc"));
    }

    /// <summary>
    ///     vg13 meltdown(): burns the limb it's in and becomes an unrecognisable melted implant.
    /// </summary>
    public void Meltdown(Entity<VgImplantComponent> ent)
    {
        if (HasComp<VgPaxImplantComponent>(ent))
        {
            Denature(ent);
            return;
        }

        if (Host(ent) is { } host)
        {
            var limb = CompOrNull<VgInLimbComponent>(ent)?.Limb;
            var limbName = limb != null && TryComp<VgBodyComponent>(host, out var body) &&
                           body.Limbs.TryGetValue(limb, out var vgLimb)
                ? Loc.GetString("vg-implant-melting-limb", ("limb", Loc.GetString(vgLimb.Name)))
                : Loc.GetString("vg-implant-melting-you");
            _vgPopup.Self(host, Loc.GetString("vg-implant-melting", ("where", limbName)), null);

            var burn = new DamageSpecifier();
            burn.DamageDict[VgDamageTranslation.Burn] = 15;
            if (limb != null)
                burn = burn.WithVgZone(limb);
            _damageable.TryChangeDamage(host, burn, ignoreResistances: true);
        }

        Melt(ent, Loc.GetString("vg-implant-melted-unknown-name"), Loc.GetString("vg-implant-melted-unknown-desc"));
    }

    /// <summary>
    ///     vg13 peace implant meltdown(): it dies.
    /// </summary>
    private void Denature(Entity<VgImplantComponent> ent)
    {
        if (!Works(ent.Comp))
            return;

        _vgPopup.Visible(ent, Loc.GetString("vg-implant-denatures", ("implant", ent.Owner)), null, null);
        Melt(ent, Loc.GetString("vg-implant-denatured-name"), Loc.GetString("vg-implant-denatured-desc"));
    }

    private void Melt(Entity<VgImplantComponent> ent, string name, string desc)
    {
        ent.Comp.Malfunction = VgImplantMalfunction.Permanent;
        Dirty(ent);
        _malfunctioning.Remove(ent);
        _meta.SetEntityName(ent, name);
        _meta.SetEntityDescription(ent, desc);
        _appearance.SetData(ent, VgImplantVisuals.Melted, true);
    }

    #region Emotes

    /// <summary>
    ///     The hotbar button of implants that only had an emote in vg13.
    /// </summary>
    public static readonly EntProtoId ActivateAction = "ActionVgActivateImplant";

    private void OnEmoteTriggerMapInit(Entity<VgEmoteTriggerComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.RandomEmote)
            ent.Comp.Emote = _random.Pick(VgEmotes.Activation);
    }

    /// <summary>
    ///     vg13 implanted(): the emote is picked (typed by whoever implants it, for some) and someone is told how to use
    ///     it. With <c>vg.implant_buttons</c> off, the hotbar button goes away and only the emote is left.
    /// </summary>
    private void OnEmoteTriggerImplanted(Entity<VgEmoteTriggerComponent> ent, ref ImplantImplantedEvent args)
    {
        var host = args.Implanted;
        if (!_cfg.GetCVar(VgCCVars.ImplantButtons) &&
            TryComp<SubdermalImplantComponent>(ent, out var subdermal) && subdermal.Action is { } action)
        {
            _actions.RemoveAction(host, action);
            ent.Comp.HiddenAction = action;
            subdermal.Action = null;
            Dirty(ent.Owner, subdermal);
        }

        var implanter = CompOrNull<VgImplantComponent>(ent)?.Implanter;
        if (ent.Comp.ChooseEmote && implanter is { } user && TryComp<ActorComponent>(user, out var actor))
        {
            ChooseEmote(ent, actor.PlayerSession, user, host);
            return;
        }

        if (ent.Comp.Emote.Length == 0)
            ent.Comp.Emote = _random.Pick(VgEmotes.Activation);

        TellHowTo(ent, host, implanter);
    }

    private void OnEmoteTriggerRemoved(Entity<VgEmoteTriggerComponent> ent, ref ImplantRemovedEvent args)
    {
        if (ent.Comp.HiddenAction is { } action)
            QueueDel(action);
        ent.Comp.HiddenAction = null;
    }

    private void ChooseEmote(Entity<VgEmoteTriggerComponent> ent, ICommonSession session, EntityUid user, EntityUid host)
    {
        _dialog.OpenDialog<string>(session,
            Loc.GetString("vg-implant-choose-emote-title", ("implant", ent.Owner)),
            Loc.GetString("vg-implant-choose-emote-prompt"),
            chosen =>
            {
                if (TerminatingOrDeleted(ent))
                    return;

                chosen = VgEmotes.Normalize(chosen);
                if (chosen.Length > 0)
                    ent.Comp.Emote = chosen;
                else if (ent.Comp.Emote.Length == 0)
                    ent.Comp.Emote = _random.Pick(VgEmotes.Activation);

                TellHowTo(ent, host, user);
            },
            () =>
            {
                if (TerminatingOrDeleted(ent))
                    return;

                if (ent.Comp.Emote.Length == 0)
                    ent.Comp.Emote = _random.Pick(VgEmotes.Activation);
                TellHowTo(ent, host, user);
            });
    }

    private void TellHowTo(Entity<VgEmoteTriggerComponent> ent, EntityUid host, EntityUid? implanter)
    {
        if (ent.Comp.Silent)
            return;

        var who = ent.Comp.TellImplanter ? implanter : host;
        if (who == null)
            return;

        var subject = who == host ? Loc.GetString("vg-implant-yourself") : Name(host);
        _vgPopup.Self(who.Value,
            Loc.GetString(ent.Comp.HowTo, ("emote", ent.Comp.Emote), ("host", subject), ("implant", ent.Owner)),
            null,
            Content.Shared.Popups.PopupType.Medium);
    }

    /// <summary>
    ///     SS14's deathgasp emote (dying, or typing <c>*deathgasp</c>) is vg13's <c>deathgasp</c>.
    /// </summary>
    private void OnHostSs14Emote(Entity<ImplantedComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID.EndsWith("Deathgasp"))
            RelayEmote(ent, "deathgasp", "deathgasp");
    }

    private void OnHostEmote(Entity<ImplantedComponent> ent, ref VgEmoteEvent args)
    {
        // A typed *deathgasp is SS14's emote too, and comes through OnHostSs14Emote.
        if (args.Typed is "deathgasp" or "deathgasps")
            return;

        RelayEmote(ent, args.Emote, args.Typed);
    }

    /// <summary>
    ///     vg13 <c>/event/emote</c>: every implant listening for this emote goes off.
    /// </summary>
    private void RelayEmote(Entity<ImplantedComponent> ent, string? key, string typed)
    {
        foreach (var implant in ent.Comp.ImplantContainer.ContainedEntities.ToList())
        {
            if (TryComp<VgEmoteTriggerComponent>(implant, out var trigger) && trigger.Emote.Length > 0 &&
                (trigger.Emote == key || trigger.Emote == typed))
            {
                Fire((implant, trigger), ent);
            }
        }
    }

    /// <summary>
    ///     The implant's hotbar button does what its emote does.
    /// </summary>
    private void OnActivateButton(Entity<VgEmoteTriggerComponent> ent, ref VgActivateImplantEvent args)
    {
        if (args.Handled || Host(ent) != args.Performer)
            return;

        args.Handled = Fire(ent, args.Performer);
    }

    /// <summary>
    ///     vg13 trigger(): sets the implant off, if it works and has uses left. SS14's implants do what their own
    ///     hotbar button does.
    /// </summary>
    public bool Fire(Entity<VgEmoteTriggerComponent> ent, EntityUid host)
    {
        if (!Works(CompOrNull<VgImplantComponent>(ent)) || ent.Comp.Uses == 0)
            return false;

        var actionUid = CompOrNull<SubdermalImplantComponent>(ent)?.Action ?? ent.Comp.HiddenAction;
        ActionComponent? action = null;
        if (actionUid != null && (!TryComp(actionUid, out action) ||
                                  Prototype(actionUid.Value)?.ID == ActivateAction.Id))
        {
            action = null;
        }

        if (action is { Cooldown: { } cooldown } && cooldown.End > _timing.CurTime)
            return false;

        if (ent.Comp.Uses > 0)
            ent.Comp.Uses--;

        if (ent.Comp.TriggeredMessage is { } message)
            _vgPopup.Self(host, Loc.GetString(message), null, Content.Shared.Popups.PopupType.Medium);

        if (action != null)
            _actions.PerformAction(host, (actionUid!.Value, action), predicted: false);
        else
            _trigger.Trigger(ent, host, predicted: false);
        return true;
    }

    #endregion
}

/// <summary>
///     Raised on a vg13 implant hit by an EMP, for its own emp_act().
/// </summary>
[ByRefEvent]
public record struct VgImplantEmpEvent(bool Handled = false);
