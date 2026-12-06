using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared.DragDrop;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's body scanner. Clicks, drags and verbs are handled on both sides, so the client doesn't run anything else
///     for them; putting people in and out (which moves them) and the scan are the server's.
/// </summary>
public abstract class SharedVgBodyScannerSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBodyScannerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgBodyScannerComponent, CanDropTargetEvent>(OnCanDropTarget);
        SubscribeLocalEvent<VgBodyScannerComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgBodyScannerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBodyScannerComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgBodyScannerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgBodyScannerComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
        SubscribeLocalEvent<VgBodyScannerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgBodyScannerComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgBodyScannerComponent, GotEmaggedEvent>(OnEmagged);
    }

    private void OnStartup(Entity<VgBodyScannerComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
        UpdateOccupied(ent);
    }

    protected ContainerSlot Slot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgBodyScannerComponent.ContainerId);
    }

    public EntityUid? Occupant(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgBodyScannerComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>
    ///     vg13 MouseDropTo() turns away simple animals and robots: here, anything without a vg13 body.
    /// </summary>
    public bool Fits(EntityUid uid)
    {
        return HasComp<VgBodyComponent>(uid);
    }

    private void OnCanDropTarget(Entity<VgBodyScannerComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = Fits(args.Dragged);
        args.Handled = true;
    }

    private void OnDragDropTarget(Entity<VgBodyScannerComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !Fits(args.Dragged))
            return;

        args.Handled = true;
        MouseDropTo(ent, args.Dragged, args.User);
    }

    private void OnInteractUsing(Entity<VgBodyScannerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgGrabItemComponent>(args.Used, out var grab))
            return;

        args.Handled = true;
        InsertGrabbed(ent, args.User, (args.Used, grab));
    }

    private void OnInteractHand(Entity<VgBodyScannerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Show(ent, args.User);
    }

    private void OnGetVerbs(Entity<VgBodyScannerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-body-scanner-eject-verb"),
            Category = VerbCategory.Eject,
            Act = () => EjectVerb(ent, user),
        });

        if (Fits(user))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-body-scanner-enter-verb"),
                Act = () => MoveInside(ent, user),
            });
        }
    }

    private void OnRelayMovement(Entity<VgBodyScannerComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        RelayMove(ent, args.Entity);
    }

    private void OnInserted(Entity<VgBodyScannerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == VgBodyScannerComponent.ContainerId)
            UpdateOccupied(ent);
    }

    private void OnRemoved(Entity<VgBodyScannerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == VgBodyScannerComponent.ContainerId)
            UpdateOccupied(ent);
    }

    protected virtual void UpdateOccupied(Entity<VgBodyScannerComponent> ent)
    {
        _appearance.SetData(ent, VgBodyScannerVisuals.Occupied, Occupant(ent) != null);
    }

    /// <summary>
    ///     vg13 emag_act(): turns the X-ray dosage limiter off, or back on.
    /// </summary>
    private void OnEmagged(Entity<VgBodyScannerComponent> ent, ref GotEmaggedEvent args)
    {
        args.Handled = true;
        args.Repeatable = true;
        ent.Comp.Emagged = !ent.Comp.Emagged;
        Dirty(ent);
        EmagMessage(ent, args.UserUid);
    }

    protected virtual void MouseDropTo(Entity<VgBodyScannerComponent> ent, EntityUid target, EntityUid user)
    {
    }

    protected virtual void InsertGrabbed(Entity<VgBodyScannerComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
    }

    protected virtual void Show(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
    }

    protected virtual void EjectVerb(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
    }

    protected virtual void MoveInside(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
    }

    protected virtual void RelayMove(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
    }

    protected virtual void EmagMessage(Entity<VgBodyScannerComponent> ent, EntityUid user)
    {
    }
}
