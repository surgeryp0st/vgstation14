using Content.Server.Chat.Systems;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13 /obj/machinery/dna_scannernew: putting people in and taking them out, the lock and the beaker.
/// </summary>
public sealed class VgDnaScannerSystem : SharedVgDnaScannerSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PowerStateSystem _powerState = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDnaScannerComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnTerminating(Entity<VgDnaScannerComponent> ent, ref EntityTerminatingEvent args)
    {
        Containers.EmptyContainer(Slot(ent), force: true);
        Containers.EmptyContainer(BeakerSlot(ent), force: true);
    }

    protected override void UpdateOccupied(Entity<VgDnaScannerComponent> ent)
    {
        base.UpdateOccupied(ent);

        if (HasComp<PowerStateComponent>(ent))
            _powerState.SetWorkingState(ent.Owner, Occupant(ent) != null);
    }

    /// <summary>
    ///     vg13 put_in() (from MouseDropTo(), a grab or move_inside()).
    /// </summary>
    protected override void PutIn(Entity<VgDnaScannerComponent> ent, EntityUid target, EntityUid user)
    {
        if (Containers.IsEntityInContainer(target) || Transform(target).Anchored)
            return;

        if (target == user)
        {
            if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || !_actionBlocker.CanInteract(user, ent))
                return;
        }
        else
        {
            if (!_interaction.InRangeUnobstructed(user, target) || !_interaction.InRangeUnobstructed(user, ent.Owner) ||
                !_actionBlocker.CanInteract(user, ent))
            {
                return;
            }

            if (!HasComp<HandsComponent>(user))
            {
                Chat(user, Loc.GetString("vg-dna-scanner-no-means"));
                return;
            }
        }

        if (Occupant(ent) != null)
        {
            Chat(user, Loc.GetString("vg-dna-scanner-occupied", ("scanner", Name(ent))));
            return;
        }

        _grab.Release(user);

        var message = target == user
            ? Loc.GetString("vg-dna-scanner-climbs-in", ("user", Who(user)), ("scanner", Name(ent)))
            : Loc.GetString("vg-dna-scanner-places", ("user", Who(user)), ("target", Who(target)), ("scanner", Name(ent)));
        _vgPopup.Visible(ent, VgHtml.ToMarkup(message), null, null);
        Containers.Insert(target, Slot(ent));
    }

    /// <summary>
    ///     vg13 attackby() with a glass container: it goes in as the rejuvenator beaker.
    /// </summary>
    protected override void AddBeaker(Entity<VgDnaScannerComponent> ent, EntityUid beaker, EntityUid user)
    {
        if (_solutions.TryGetFitsInDispenser(beaker, out _, out var solution) &&
            solution.MaxVolume > ent.Comp.MaxBeakerVolume)
        {
            Chat(user, Loc.GetString("vg-dna-scanner-too-big", ("item", Name(beaker))));
            return;
        }

        if (Beaker(ent) != null)
        {
            Chat(user, Loc.GetString("vg-dna-scanner-beaker-loaded"));
            return;
        }

        if (!_hands.TryDrop(user, beaker) || !Containers.Insert(beaker, BeakerSlot(ent)))
            return;

        _vgPopup.Visible(user, VgHtml.ToMarkup(Loc.GetString("vg-dna-scanner-adds-beaker", ("user", Who(user)),
                ("item", Name(beaker)), ("scanner", Name(ent)))),
            VgHtml.ToMarkup(Loc.GetString("vg-dna-scanner-you-add-beaker", ("item", Name(beaker)), ("scanner", Name(ent)))),
            null);
    }

    public void EjectBeaker(Entity<VgDnaScannerComponent> ent)
    {
        Containers.EmptyContainer(BeakerSlot(ent), force: true);
    }

    /// <summary>vg13 verb/eject().</summary>
    protected override void EjectVerb(Entity<VgDnaScannerComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user))
            return;

        GoOut(ent);
    }

    /// <summary>vg13 relaymove(): moving inside gets you out, if you can.</summary>
    protected override void RelayMove(Entity<VgDnaScannerComponent> ent, EntityUid user)
    {
        if (!_mobState.IsAlive(user) || _status.IsParalysed(user) || _status.IsAsleep(user))
            return;

        GoOut(ent);
    }

    /// <summary>vg13 go_out(): not while it's locked.</summary>
    public bool GoOut(Entity<VgDnaScannerComponent> ent)
    {
        if (Occupant(ent) == null)
            return false;

        if (ent.Comp.Locked)
        {
            _chat.TrySendInGameICMessage(ent, Loc.GetString("vg-dna-scanner-locked-say", ("scanner", base.Name(ent))),
                InGameICChatType.Speak, false, ignoreActionBlocker: true);
            return false;
        }

        Containers.EmptyContainer(Slot(ent), force: true);
        return true;
    }

    public void SetLocked(Entity<VgDnaScannerComponent> ent, bool locked)
    {
        ent.Comp.Locked = locked;
        Dirty(ent);
    }

    private void Chat(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Identity.Name(uid, EntityManager));
    }

    private new string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }
}
