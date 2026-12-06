using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared.Chemistry.Components;
using Content.Shared.DragDrop;
using Content.Shared.Interaction;
using Content.Shared.Movement.Events;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's cryo cell. Clicks, drags and verbs are handled on both sides so the client runs nothing else for them;
///     everything they do (moving people and beakers, the gas, healing) is the server's.
/// </summary>
public abstract class SharedVgCryoCellSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCryoCellComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgCryoCellComponent, CanDropTargetEvent>(OnCanDropTarget);
        SubscribeLocalEvent<VgCryoCellComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgCryoCellComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCryoCellComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCryoCellComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgCryoCellComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<VgCryoCellComponent, ContainerRelayMovementEntityEvent>(OnRelayMovement);
    }

    private void OnStartup(Entity<VgCryoCellComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
        BeakerSlot(ent);
    }

    protected ContainerSlot Slot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgCryoCellComponent.ContainerId);
    }

    protected ContainerSlot BeakerSlot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgCryoCellComponent.BeakerContainerId);
    }

    public EntityUid? Occupant(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgCryoCellComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    public EntityUid? Beaker(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgCryoCellComponent.BeakerContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>
    ///     vg13 put_mob() takes living mobs no bigger than a human, and no robots: here, anything with a vg13 body.
    /// </summary>
    public bool Fits(EntityUid uid)
    {
        return HasComp<VgBodyComponent>(uid);
    }

    private void OnCanDropTarget(Entity<VgCryoCellComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = Fits(args.Dragged);
        args.Handled = true;
    }

    private void OnDragDropTarget(Entity<VgCryoCellComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !Fits(args.Dragged))
            return;

        args.Handled = true;
        MouseDropTo(ent, args.Dragged, args.User);
    }

    /// <summary>
    ///     vg13 attackby(): a glass reagent container goes in as the beaker; a grab puts the victim in.
    /// </summary>
    private void OnInteractUsing(Entity<VgCryoCellComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<VgGrabItemComponent>(args.Used, out var grab))
        {
            args.Handled = true;
            InsertGrabbed(ent, args.User, (args.Used, grab));
            return;
        }

        if (HasComp<FitsInDispenserComponent>(args.Used))
        {
            args.Handled = true;
            InsertBeaker(ent, args.User, args.Used);
        }
    }

    private void OnInteractHand(Entity<VgCryoCellComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Show(ent, args.User);
    }

    private void OnGetVerbs(Entity<VgCryoCellComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        var inside = Occupant(ent) == user;
        if (!args.CanAccess && !inside)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-cryo-eject-verb"),
            Category = VerbCategory.Eject,
            Act = () => AltEject(ent, user),
        });

        if (inside)
            return;

        if (Fits(user))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-cryo-enter-verb"),
                Act = () => MoveInside(ent, user),
            });
        }

        if (Beaker(ent) != null)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-cryo-remove-beaker-verb"),
                Category = VerbCategory.Eject,
                Act = () => RemoveBeakerVerb(ent, user),
            });
        }
    }

    /// <summary>
    ///     vg13 AltClick(): getting the patient out, the most common action.
    /// </summary>
    private void OnGetAltVerbs(Entity<VgCryoCellComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess && Occupant(ent) != user)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-cryo-eject-verb"),
            Act = () => AltEject(ent, user),
        });
    }

    /// <summary>
    ///     vg13 relaymove(): an occupant who can move gets out.
    /// </summary>
    private void OnRelayMovement(Entity<VgCryoCellComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (Occupant(ent) == args.Entity)
            RelayMove(ent, args.Entity);
    }

    protected virtual void MouseDropTo(Entity<VgCryoCellComponent> ent, EntityUid target, EntityUid user)
    {
    }

    protected virtual void InsertGrabbed(Entity<VgCryoCellComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
    }

    protected virtual void InsertBeaker(Entity<VgCryoCellComponent> ent, EntityUid user, EntityUid beaker)
    {
    }

    protected virtual void Show(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
    }

    protected virtual void AltEject(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
    }

    protected virtual void MoveInside(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
    }

    protected virtual void RemoveBeakerVerb(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
    }

    protected virtual void RelayMove(Entity<VgCryoCellComponent> ent, EntityUid user)
    {
    }
}
