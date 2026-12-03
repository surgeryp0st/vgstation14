using Content.Server.Popups;
using Content.Shared._VG.Storage;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Storage;

/// <summary>
///     vg13 linen bins (bedsheet_bin.dm). See <see cref="VgLinenBinComponent"/>.
/// </summary>
public sealed partial class VgLinenBinSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedItemSystem _item = default!;

    private static readonly ProtoId<TagPrototype> BedsheetTag = "Bedsheet";
    private static readonly ProtoId<ItemSizePrototype> LargeSize = "Large";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLinenBinComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgLinenBinComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgLinenBinComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgLinenBinComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnMapInit(Entity<VgLinenBinComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<Container>(ent, ent.Comp.SheetsContainer);
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.HiddenContainer);
        UpdateIcon(ent);
    }

    private void OnExamined(Entity<VgLinenBinComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-linen-bin-examine", ("count", ent.Comp.Amount), ("bin", ent.Owner)));
    }

    /// <summary>vg13 attack_hand(): the last sheet put back, or a new one; anything hidden falls out of it.</summary>
    private void OnInteractHand(Entity<VgLinenBinComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (ent.Comp.Amount < 1)
            return;

        ent.Comp.Amount--;
        var sheets = _container.EnsureContainer<Container>(ent, ent.Comp.SheetsContainer);
        EntityUid sheet;
        if (sheets.ContainedEntities.Count > 0)
        {
            sheet = sheets.ContainedEntities[^1];
            _container.Remove(sheet, sheets);
        }
        else
        {
            sheet = Spawn(ent.Comp.Sheet, Transform(args.User).Coordinates);
        }

        _hands.PickupOrDrop(args.User, sheet);
        _popup.PopupEntity(Loc.GetString("vg-linen-bin-take", ("sheet", sheet), ("bin", ent.Owner)), ent, args.User);

        var hidden = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.HiddenContainer);
        if (hidden.ContainedEntity is { } item)
        {
            _container.Remove(item, hidden, destination: Transform(args.User).Coordinates);
            _popup.PopupEntity(Loc.GetString("vg-linen-bin-falls-out", ("item", item), ("sheet", sheet)), ent, args.User);
        }

        UpdateIcon(ent);
    }

    /// <summary>vg13 attackby(): a bedsheet goes back in; something smaller than large hides among the sheets.</summary>
    private void OnInteractUsing(Entity<VgLinenBinComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_tag.HasTag(args.Used, BedsheetTag))
        {
            var sheets = _container.EnsureContainer<Container>(ent, ent.Comp.SheetsContainer);
            if (!_container.Insert(args.Used, sheets))
                return;
            args.Handled = true;
            ent.Comp.Amount++;
            _popup.PopupEntity(Loc.GetString("vg-linen-bin-put", ("sheet", args.Used), ("bin", ent.Owner)), ent, args.User);
            UpdateIcon(ent);
            return;
        }

        var hidden = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.HiddenContainer);
        if (ent.Comp.Amount < 1 || hidden.ContainedEntity != null || !TryComp<ItemComponent>(args.Used, out var item))
            return;
        if (_item.GetSizePrototype(item.Size) >= _item.GetSizePrototype(LargeSize))
            return;
        if (!_container.Insert(args.Used, hidden))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("vg-linen-bin-hide", ("item", args.Used)), ent, args.User);
    }

    /// <summary>vg13 update_icon().</summary>
    private void UpdateIcon(Entity<VgLinenBinComponent> ent)
    {
        var state = ent.Comp.Amount == 0 ? "linenbin-empty"
            : ent.Comp.Amount <= ent.Comp.Full / 2 ? "linenbin-half"
            : "linenbin-full";
        _appearance.SetData(ent, VgLinenBinVisuals.State, state);
    }
}
