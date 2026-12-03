using Content.Shared._VG.Body;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DragDrop;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Pulling.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Medical;

/// <summary>
///     vg13's IV drip, roller bed, and folded things set up from your hand (roller beds, stasis bags). Clicks are
///     handled on both sides so the client runs nothing else for them; what they do is the server's.
/// </summary>
public abstract class SharedVgIVDripSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Containers = default!;
    [Dependency] protected SharedSolutionContainerSystem Solutions = default!;
    [Dependency] protected SharedToolSystem Tool = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    protected static readonly ProtoId<ToolQualityPrototype> WrenchQuality = "Anchoring";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgIVDripComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgIVDripComponent, CanDragEvent>(OnCanDrag);
        SubscribeLocalEvent<VgIVDripComponent, CanDropDraggedEvent>(OnCanDropDragged);
        SubscribeLocalEvent<VgIVDripComponent, DragDropDraggedEvent>(OnDragDropDragged);
        SubscribeLocalEvent<VgIVDripComponent, InteractUsingEvent>(OnInteractUsing);
        // The same ordering as the roller bed's (one registrar, one ordering per event).
        SubscribeLocalEvent<VgIVDripComponent, InteractHandEvent>(OnInteractHand, before: [typeof(SharedBuckleSystem)]);
        SubscribeLocalEvent<VgIVDripComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<VgIVDripComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgIVDripComponent, BeingPulledAttemptEvent>(OnBeingPulledAttempt);

        SubscribeLocalEvent<VgRollerBedComponent, CanDragEvent>(OnBedCanDrag);
        SubscribeLocalEvent<VgRollerBedComponent, CanDropDraggedEvent>(OnBedCanDropDragged);
        SubscribeLocalEvent<VgRollerBedComponent, DragDropDraggedEvent>(OnBedDragDropDragged);
        SubscribeLocalEvent<VgRollerBedComponent, InteractHandEvent>(OnBedInteractHand,
            before: [typeof(SharedBuckleSystem)]);

        SubscribeLocalEvent<VgDeployOnUseComponent, UseInHandEvent>(OnDeployUse);
    }

    private void OnStartup(Entity<VgIVDripComponent> ent, ref ComponentStartup args)
    {
        Slot(ent);
    }

    protected ContainerSlot Slot(EntityUid uid)
    {
        return Containers.EnsureContainer<ContainerSlot>(uid, VgIVDripComponent.ContainerId);
    }

    public EntityUid? Beaker(EntityUid uid)
    {
        return Containers.TryGetContainer(uid, VgIVDripComponent.ContainerId, out var container) &&
               container is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    /// <summary>
    ///     vg13 fits_in_iv_drip(): glass containers (beakers, bottles), food and drink, and pills. Returns the solution
    ///     the drip works with.
    /// </summary>
    public string? DripSolution(EntityUid uid)
    {
        if (TryComp<FitsInDispenserComponent>(uid, out var fits))
            return fits.Solution;

        if (TryComp<EdibleComponent>(uid, out var edible))
            return edible.Solution;

        return null;
    }

    public bool TryGetDripSolution(EntityUid uid, out Entity<SolutionComponent>? entity, out Solution? solution)
    {
        entity = null;
        solution = null;
        return DripSolution(uid) is { } name && Solutions.TryGetSolution(uid, name, out entity, out solution);
    }

    private void OnCanDrag(Entity<VgIVDripComponent> ent, ref CanDragEvent args)
    {
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 MouseDropFrom(): onto a person to attach them, onto a roller bed to lock to it, anywhere to detach.
    /// </summary>
    private void OnCanDropDragged(Entity<VgIVDripComponent> ent, ref CanDropDraggedEvent args)
    {
        args.CanDrop = ent.Comp.Attached != null || HasComp<VgBodyComponent>(args.Target) ||
                       HasComp<VgRollerBedComponent>(args.Target);
        args.Handled = true;
    }

    private void OnDragDropDragged(Entity<VgIVDripComponent> ent, ref DragDropDraggedEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        MouseDropFrom(ent, args.User, args.Target);
    }

    /// <summary>
    ///     vg13 attackby(): a wrench takes it apart; a container that fits goes on, swapping out the old one.
    /// </summary>
    private void OnInteractUsing(Entity<VgIVDripComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (Tool.HasQuality(args.Used, WrenchQuality) || DripSolution(args.Used) != null ||
            HasComp<SolutionContainerManagerComponent>(args.Used))
        {
            args.Handled = true;
            AttackBy(ent, args.User, args.Used);
        }
    }

    /// <summary>
    ///     vg13 attack_hand(): detaches the patient, or else takes the container off.
    /// </summary>
    private void OnInteractHand(Entity<VgIVDripComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Attached == null && Beaker(ent) == null)
            return;

        args.Handled = true;
        AttackHand(ent, args.User);
    }

    /// <summary>
    ///     vg13 Toggle Mode verb, which AltClick() also runs.
    /// </summary>
    private void OnGetAltVerbs(Entity<VgIVDripComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-iv-drip-toggle-verb"),
            Act = () => ToggleMode(ent, user),
        });
    }

    /// <summary>
    ///     vg13 examine().
    /// </summary>
    private void OnExamined(Entity<VgIVDripComponent> ent, ref ExaminedEvent args)
    {
        var name = Name(ent);
        args.PushMarkup(Loc.GetString(ent.Comp.Injecting ? "vg-iv-drip-examine-injecting" : "vg-iv-drip-examine-drawing",
            ("drip", name)));
        args.PushMarkup(Loc.GetString("vg-iv-drip-examine-attached",
            ("who", ent.Comp.Attached is { } attached && Exists(attached) ? Name(attached) : Loc.GetString("vg-iv-drip-no-one"))));

        if (Beaker(ent) is not { } beaker)
        {
            args.PushMarkup(Loc.GetString("vg-iv-drip-examine-none"));
            return;
        }

        if (!TryGetDripSolution(beaker, out _, out var solution) || solution!.Contents.Count == 0)
        {
            args.PushMarkup(Loc.GetString("vg-iv-drip-examine-empty", ("beaker", Name(beaker))));
            return;
        }

        if (solution.Contents.Count == 1 && solution.Contents[0].Reagent.Prototype == "Blood")
        {
            args.PushMarkup(Loc.GetString("vg-iv-drip-examine-blood", ("beaker", Name(beaker)),
                ("amount", solution.Volume)));
            return;
        }

        args.PushMarkup(Loc.GetString("vg-iv-drip-examine-solution", ("beaker", Name(beaker))));
        foreach (var reagent in solution.Contents)
        {
            var reagentName = _proto.TryIndex<ReagentPrototype>(reagent.Reagent.Prototype, out var proto)
                ? proto.LocalizedName
                : reagent.Reagent.Prototype.ToString();
            args.PushMarkup(Loc.GetString("vg-iv-drip-examine-reagent", ("amount", reagent.Quantity),
                ("reagent", reagentName)));
        }
    }

    /// <summary>
    ///     Locked to a roller bed, it goes where the bed goes; pull the bed.
    /// </summary>
    private void OnBeingPulledAttempt(Entity<VgIVDripComponent> ent, ref BeingPulledAttemptEvent args)
    {
        if (ent.Comp.Bed != null)
            args.Cancel();
    }

    private void OnBedCanDrag(Entity<VgRollerBedComponent> ent, ref CanDragEvent args)
    {
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 roller bed MouseDropFrom(): dragged onto yourself, it folds up.
    /// </summary>
    private void OnBedCanDropDragged(Entity<VgRollerBedComponent> ent, ref CanDropDraggedEvent args)
    {
        args.CanDrop = args.Target == args.User;
        args.Handled = true;
    }

    private void OnBedDragDropDragged(Entity<VgRollerBedComponent> ent, ref DragDropDraggedEvent args)
    {
        if (args.Handled || args.Target != args.User)
            return;

        args.Handled = true;
        Collapse(ent, args.User);
    }

    /// <summary>
    ///     vg13 manual_unbuckle(): with nobody on it, a hand on the bed detaches its IV drip.
    /// </summary>
    private void OnBedInteractHand(Entity<VgRollerBedComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.IV == null ||
            TryComp<StrapComponent>(ent, out var strap) && strap.BuckledEntities.Count > 0)
        {
            return;
        }

        args.Handled = true;
        DetachFromBed(ent, args.User);
    }

    private void OnDeployUse(Entity<VgDeployOnUseComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Deploy(ent, args.User);
    }

    protected virtual void MouseDropFrom(Entity<VgIVDripComponent> ent, EntityUid user, EntityUid target)
    {
    }

    protected virtual void AttackBy(Entity<VgIVDripComponent> ent, EntityUid user, EntityUid used)
    {
    }

    protected virtual void AttackHand(Entity<VgIVDripComponent> ent, EntityUid user)
    {
    }

    protected virtual void ToggleMode(Entity<VgIVDripComponent> ent, EntityUid user)
    {
    }

    protected virtual void Collapse(Entity<VgRollerBedComponent> ent, EntityUid user)
    {
    }

    protected virtual void DetachFromBed(Entity<VgRollerBedComponent> ent, EntityUid user)
    {
    }

    protected virtual void Deploy(Entity<VgDeployOnUseComponent> ent, EntityUid user)
    {
    }
}
