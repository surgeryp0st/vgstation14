using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared.DragDrop;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's sleeper. Clicks, drags and verbs are handled on both sides so the client runs nothing else for them;
///     putting people in and out, injecting and waking are the server's.
/// </summary>
public abstract class SharedVgSleeperSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgSleeperComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgSleeperComponent, CanDropTargetEvent>(OnCanDropTarget);
        SubscribeLocalEvent<VgSleeperComponent, DragDropTargetEvent>(OnDragDropTarget);
        SubscribeLocalEvent<VgSleeperComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSleeperComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgSleeperComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgSleeperComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<VgSleeperComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgSleeperComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgSleeperComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgSleeperComponent, VgSleeperEnterDoAfterEvent>(OnEnterDoAfter);
    }

    private void OnStartup(Entity<VgSleeperComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
        UpdateOccupied(ent);
    }

    protected ContainerSlot Slot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgSleeperComponent.ContainerId);
    }

    public EntityUid? Occupant(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgSleeperComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>
    ///     vg13 put_mob() turns away simple animals and robots: here, anything without a vg13 body.
    /// </summary>
    public bool Fits(EntityUid uid)
    {
        return HasComp<VgBodyComponent>(uid);
    }

    private void OnCanDropTarget(Entity<VgSleeperComponent> ent, ref CanDropTargetEvent args)
    {
        args.CanDrop = Fits(args.Dragged);
        args.Handled = true;
    }

    private void OnDragDropTarget(Entity<VgSleeperComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !Fits(args.Dragged))
            return;

        args.Handled = true;
        MouseDropTo(ent, args.Dragged, args.User);
    }

    private void OnInteractUsing(Entity<VgSleeperComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgGrabItemComponent>(args.Used, out var grab))
            return;

        args.Handled = true;
        InsertGrabbed(ent, args.User, (args.Used, grab));
    }

    private void OnInteractHand(Entity<VgSleeperComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Show(ent, args.User);
    }

    private void OnGetVerbs(Entity<VgSleeperComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        var inside = Occupant(ent) == user;
        if (!args.CanAccess && !inside)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-sleeper-eject-verb"),
            Category = VerbCategory.Eject,
            Act = () => EjectVerb(ent, user),
        });

        if (!inside && Fits(user))
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-sleeper-enter-verb"),
                Act = () => MoveInside(ent, user),
            });
        }
    }

    /// <summary>
    ///     vg13 AltClick(): the wake-up cycle.
    /// </summary>
    private void OnGetAltVerbs(Entity<VgSleeperComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || Occupant(ent) == args.User)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-sleeper-wakeup-verb"),
            Act = () => AltWakeUp(ent, user),
        });
    }

    private void OnInserted(Entity<VgSleeperComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == VgSleeperComponent.ContainerId)
            UpdateOccupied(ent);
    }

    private void OnRemoved(Entity<VgSleeperComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == VgSleeperComponent.ContainerId)
            UpdateOccupied(ent);
    }

    protected virtual void UpdateOccupied(Entity<VgSleeperComponent> ent)
    {
        _appearance.SetData(ent, VgSleeperVisuals.Occupied, Occupant(ent) != null);
    }

    /// <summary>
    ///     vg13 emag_act(): shorts out the overdose prevention system, for good.
    /// </summary>
    private void OnEmagged(Entity<VgSleeperComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Emagged)
            return;

        args.Handled = true;
        ent.Comp.Emagged = true;
        Dirty(ent);
        EmagMessage(ent, args.UserUid);
    }

    private void OnEnterDoAfter(Entity<VgSleeperComponent> ent, ref VgSleeperEnterDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        FinishMoveInside(ent, args.User);
    }

    protected virtual void MouseDropTo(Entity<VgSleeperComponent> ent, EntityUid target, EntityUid user)
    {
    }

    protected virtual void InsertGrabbed(Entity<VgSleeperComponent> ent, EntityUid user, Entity<VgGrabItemComponent> grab)
    {
    }

    protected virtual void Show(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }

    protected virtual void EjectVerb(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }

    protected virtual void MoveInside(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }

    protected virtual void FinishMoveInside(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }

    protected virtual void AltWakeUp(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }

    protected virtual void EmagMessage(Entity<VgSleeperComponent> ent, EntityUid user)
    {
    }
}
