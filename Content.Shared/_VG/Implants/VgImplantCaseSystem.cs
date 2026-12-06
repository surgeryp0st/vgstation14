using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 implant cases, the implant pad and the compressed matter implanter: implants move between cases and
///     implanters, cases go in the pad, and the (C) implanter scans an item into its implant.
/// </summary>
public sealed class VgImplantCaseSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgImplantCaseComponent, InteractUsingEvent>(OnCaseInteractUsing, before: [typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<VgImplantCaseComponent, ItemSlotInsertAttemptEvent>(OnCaseInsertAttempt);
        SubscribeLocalEvent<VgImplantCaseComponent, EntInsertedIntoContainerMessage>(OnCaseChanged);
        SubscribeLocalEvent<VgImplantCaseComponent, EntRemovedFromContainerMessage>(OnCaseChanged);
        SubscribeLocalEvent<VgImplantCaseComponent, ExaminedEvent>(OnCaseExamined);

        SubscribeLocalEvent<VgImplantPadComponent, EntInsertedIntoContainerMessage>(OnPadChanged);
        SubscribeLocalEvent<VgImplantPadComponent, EntRemovedFromContainerMessage>(OnPadChanged);

        SubscribeLocalEvent<VgCompressedImplanterComponent, AfterInteractEvent>(OnCompressedAfterInteract);
        SubscribeLocalEvent<VgCompressedImplanterComponent, EntInsertedIntoContainerMessage>(OnCompressedChanged);
        SubscribeLocalEvent<VgCompressedImplanterComponent, EntRemovedFromContainerMessage>(OnCompressedChanged);
        SubscribeLocalEvent<VgCompressedImplanterComponent, MapInitEvent>(OnCompressedMapInit);
    }

    public static bool Broken(VgImplantComponent? implant)
    {
        return implant?.Malfunction == VgImplantMalfunction.Permanent;
    }

    public EntityUid? CaseImplant(EntityUid implantCase)
    {
        return _itemSlots.GetItemOrNull(implantCase, VgImplantCaseComponent.SlotId);
    }

    /// <summary>
    ///     vg13 implantcase/attackby(): a broken implant won't go back in; an implanter swaps its implant with the case.
    /// </summary>
    private void OnCaseInteractUsing(Entity<VgImplantCaseComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (Broken(CompOrNull<VgImplantComponent>(args.Used)) && HasComp<SubdermalImplantComponent>(args.Used))
        {
            _popup.PopupClient(Loc.GetString("vg-implant-case-broken"), ent, args.User);
            args.Handled = true;
            return;
        }

        if (TryComp<InjectorComponent>(args.Used, out var injector) && CaseImplant(ent) is { } chemImplant &&
            TryComp<VgChemImplantComponent>(chemImplant, out var chem) &&
            _proto.Index(injector.ActiveModeProtoId).Behavior.HasFlag(InjectorBehavior.Inject))
        {
            // Server-side: the client doesn't inject the case itself.
            args.Handled = true;
            if (_net.IsServer)
                InjectImplant(ent, (args.Used, injector), (chemImplant, chem), args.User);
            return;
        }

        if (!TryComp<ImplanterComponent>(args.Used, out var implanter) ||
            !_itemSlots.TryGetSlot(args.Used, ImplanterComponent.ImplanterSlotId, out var implanterSlot) ||
            !_itemSlots.TryGetSlot(ent.Owner, VgImplantCaseComponent.SlotId, out var caseSlot))
        {
            return;
        }

        args.Handled = true;
        if (implanterSlot.Item is { } loaded)
        {
            if (caseSlot.HasItem)
                return;

            if (_itemSlots.TryEject(args.Used, implanterSlot, null, out _))
                _itemSlots.TryInsert(ent, caseSlot, loaded, null);
        }
        else if (caseSlot.Item is { } stored)
        {
            if (_itemSlots.TryEject(ent, caseSlot, null, out _))
                _itemSlots.TryInsert(args.Used, implanterSlot, stored, null);
        }

        Dirty(args.Used, implanter);
    }

    /// <summary>
    ///     vg13 implantcase/on_syringe_injection(): a syringe fills the chem implant inside.
    /// </summary>
    private void InjectImplant(EntityUid implantCase, Entity<InjectorComponent> syringe, Entity<VgChemImplantComponent> implant, EntityUid user)
    {
        if (!_solutions.TryGetSolution(syringe.Owner, syringe.Comp.SolutionName, out var from, out var fromSolution) ||
            !_solutions.TryGetSolution(implant.Owner, implant.Comp.Solution, out var into, out var intoSolution))
        {
            return;
        }

        if (intoSolution.AvailableVolume <= 0)
        {
            _popup.PopupEntity(Loc.GetString("vg-implant-case-full", ("case", implantCase)), implantCase, user);
            return;
        }

        var amount = FixedPoint2.Min(syringe.Comp.CurrentTransferAmount ?? fromSolution.Volume, fromSolution.Volume);
        amount = FixedPoint2.Min(amount, intoSolution.AvailableVolume);
        if (amount <= 0)
            return;

        var moved = _solutions.SplitSolution(from.Value, amount);
        _solutions.TryAddSolution(into.Value, moved);
        _popup.PopupEntity(Loc.GetString("vg-implant-case-injected",
                ("amount", amount), ("syringe", syringe.Owner), ("left", fromSolution.Volume)),
            implantCase, user);
    }

    private void OnCaseInsertAttempt(Entity<VgImplantCaseComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (Broken(CompOrNull<VgImplantComponent>(args.Item)))
            args.Cancelled = true;
    }

    /// <summary>
    ///     vg13 implantcase/update(): <c>implantcase-[imp._color]</c>.
    /// </summary>
    private void OnCaseChanged(EntityUid uid, VgImplantCaseComponent comp, ContainerModifiedMessage args)
    {
        if (args.Container.ID != VgImplantCaseComponent.SlotId)
            return;

        var color = "0";
        if (CaseImplant(uid) is { } implant)
            color = CompOrNull<VgImplantComponent>(implant)?.Color ?? "b";

        _appearance.SetData(uid, VgImplantCaseVisuals.Color, color);
    }

    private void OnCaseExamined(Entity<VgImplantCaseComponent> ent, ref ExaminedEvent args)
    {
        if (CaseImplant(ent) is { } implant)
            args.PushMarkup(Loc.GetString("vg-implant-case-loaded", ("implant", implant)));
    }

    private void OnPadChanged(EntityUid uid, VgImplantPadComponent comp, ContainerModifiedMessage args)
    {
        if (args.Container.ID != VgImplantPadComponent.SlotId)
            return;

        var full = _itemSlots.GetItemOrNull(uid, VgImplantPadComponent.SlotId) != null;
        _appearance.SetData(uid, VgImplantCaseVisuals.Color, full ? "1" : "0");
    }

    /// <summary>
    ///     vg13 implanter/compressed/afterattack(): puts the item it's used on into the implant.
    /// </summary>
    private void OnCompressedAfterInteract(Entity<VgCompressedImplanterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || HasComp<MobStateComponent>(target) ||
            !HasComp<Content.Shared.Item.ItemComponent>(target) ||
            _itemSlots.GetItemOrNull(ent.Owner, ImplanterComponent.ImplanterSlotId) is not { } implant ||
            !HasComp<VgCompressedImplantComponent>(implant))
        {
            return;
        }

        args.Handled = true;
        var scanned = _containers.EnsureContainer<ContainerSlot>(implant, VgCompressedImplantComponent.ContainerId);
        if (scanned.ContainedEntity != null)
        {
            _popup.PopupClient(Loc.GetString("vg-implanter-compressed-full"), ent, args.User);
            return;
        }

        _containers.Insert(target, scanned);
        UpdateCompressed(ent);
    }

    private void OnCompressedChanged(EntityUid uid, VgCompressedImplanterComponent comp, ContainerModifiedMessage args)
    {
        if (args.Container.ID == ImplanterComponent.ImplanterSlotId)
            UpdateCompressed(uid);
    }

    private void OnCompressedMapInit(Entity<VgCompressedImplanterComponent> ent, ref MapInitEvent args)
    {
        UpdateCompressed(ent);
    }

    /// <summary>
    ///     vg13 implanter/compressed/update(): cimplanter0 empty, 1 loaded, 2 with an item scanned in.
    /// </summary>
    private void UpdateCompressed(EntityUid uid)
    {
        var state = "0";
        if (_itemSlots.GetItemOrNull(uid, ImplanterComponent.ImplanterSlotId) is { } implant)
            state = CompressedItem(implant) != null ? "2" : "1";

        _appearance.SetData(uid, VgImplantCaseVisuals.Color, state);
    }

    public EntityUid? CompressedItem(EntityUid implant)
    {
        return _containers.TryGetContainer(implant, VgCompressedImplantComponent.ContainerId, out var container) &&
               container.ContainedEntities.Count > 0
            ? container.ContainedEntities[0]
            : null;
    }
}
