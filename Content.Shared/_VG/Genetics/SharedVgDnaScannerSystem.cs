using Content.Shared._VG.Combat;
using Content.Shared.Chemistry.Components;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13's DNA modifier. Clicks, drags and verbs are claimed on both sides so the client runs nothing else for them;
///     putting people in and out (which moves them) is the server's.
/// </summary>
public abstract class SharedVgDnaScannerSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDnaScannerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgDnaScannerComponent, CanDropTargetEvent>(OnCanDropTarget);
        SubscribeLocalEvent<VgDnaScannerComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgDnaScannerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgDnaScannerComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgDnaScannerComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
        SubscribeLocalEvent<VgDnaScannerComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgDnaScannerComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnStartup(Entity<VgDnaScannerComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
        BeakerSlot(ent);
        UpdateOccupied(ent);
    }

    protected ContainerSlot Slot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgDnaScannerComponent.ContainerId);
    }

    protected ContainerSlot BeakerSlot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgDnaScannerComponent.BeakerId);
    }

    public EntityUid? Occupant(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgDnaScannerComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    public EntityUid? Beaker(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgDnaScannerComponent.BeakerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>vg13 put_in(): carbons only; here, anything with DNA.</summary>
    public bool Fits(EntityUid uid)
    {
        return HasComp<VgDnaComponent>(uid);
    }

    private void OnCanDropTarget(Entity<VgDnaScannerComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = Fits(args.Dragged);
        args.Handled = true;
    }

    private void OnDragDropTarget(Entity<VgDnaScannerComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !Fits(args.Dragged))
            return;

        args.Handled = true;
        PutIn(ent, args.Dragged, args.User);
    }

    private void OnInteractUsing(Entity<VgDnaScannerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgGrabItemComponent>(args.Used, out var grab))
        {
            args.Handled = true;
            if (Fits(grab.Victim))
                PutIn(ent, grab.Victim, args.User);
            return;
        }

        // vg13 attackby(): /obj/item/weapon/reagent_containers/glass.
        if (HasComp<FitsInDispenserComponent>(args.Used))
        {
            args.Handled = true;
            AddBeaker(ent, args.Used, args.User);
        }
    }

    private void OnGetVerbs(Entity<VgDnaScannerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-dna-scanner-eject-verb"),
            Category = VerbCategory.Eject,
            Act = () => EjectVerb(ent, user),
        });

        if (Fits(user))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-dna-scanner-enter-verb"),
                Act = () => PutIn(ent, user, user),
            });
        }
    }

    private void OnRelayMovement(Entity<VgDnaScannerComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        RelayMove(ent, args.Entity);
    }

    private void OnInserted(Entity<VgDnaScannerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == VgDnaScannerComponent.ContainerId)
            UpdateOccupied(ent);
    }

    private void OnRemoved(Entity<VgDnaScannerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == VgDnaScannerComponent.ContainerId)
            UpdateOccupied(ent);
    }

    protected virtual void UpdateOccupied(Entity<VgDnaScannerComponent> ent)
    {
        _appearance.SetData(ent, VgDnaScannerVisuals.Occupied, Occupant(ent) != null);
    }

    protected virtual void PutIn(Entity<VgDnaScannerComponent> ent, EntityUid target, EntityUid user)
    {
    }

    protected virtual void AddBeaker(Entity<VgDnaScannerComponent> ent, EntityUid beaker, EntityUid user)
    {
    }

    protected virtual void EjectVerb(Entity<VgDnaScannerComponent> ent, EntityUid user)
    {
    }

    protected virtual void RelayMove(Entity<VgDnaScannerComponent> ent, EntityUid user)
    {
    }
}
