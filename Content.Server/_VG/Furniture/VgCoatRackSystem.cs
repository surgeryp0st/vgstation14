using Content.Shared._VG.Furniture;
using Content.Shared._VG.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Furniture;

/// <summary>vg13 coat racks. See <see cref="VgCoatRackComponent"/>.</summary>
public sealed class VgCoatRackSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCoatRackComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgCoatRackComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgCoatRackComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgCoatRackComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgCoatRackComponent, Content.Shared.Destructible.DestructionEventArgs>(OnDestroyed);
    }

    private void OnInit(Entity<VgCoatRackComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, VgCoatRackComponent.SuitContainer);
        _container.EnsureContainer<ContainerSlot>(ent, VgCoatRackComponent.HatContainer);
    }

    /// <summary>vg13 /full New(): a detective's coat and hat.</summary>
    private void OnMapInit(Entity<VgCoatRackComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.StartingSuit is { } suit)
            _container.Insert(Spawn(suit, Transform(ent).Coordinates), Slot(ent, VgCoatRackComponent.SuitContainer));
        if (ent.Comp.StartingHat is { } hat)
            _container.Insert(Spawn(hat, Transform(ent).Coordinates), Slot(ent, VgCoatRackComponent.HatContainer));
        UpdateVisuals(ent);
    }

    private ContainerSlot Slot(EntityUid uid, string id)
    {
        return (ContainerSlot) _container.GetContainer(uid, id);
    }

    public EntityUid? Suit(EntityUid rack)
    {
        return Slot(rack, VgCoatRackComponent.SuitContainer).ContainedEntity;
    }

    public EntityUid? Hat(EntityUid rack)
    {
        return Slot(rack, VgCoatRackComponent.HatContainer).ContainedEntity;
    }

    /// <summary>vg13 is_type_in_list(): the entity's prototype or one of its parents.</summary>
    private bool Matches(EntityUid item, Func<string, bool> listed)
    {
        if (MetaData(item).EntityPrototype is not { } proto)
            return false;
        if (listed(proto.ID))
            return true;
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(proto.ID))
        {
            if (listed(parent.id))
                return true;
        }
        return false;
    }

    private string? SuitState(Entity<VgCoatRackComponent> ent, EntityUid item)
    {
        if (MetaData(item).EntityPrototype is not { } proto)
            return null;
        if (ent.Comp.Suits.TryGetValue(proto.ID, out var state))
            return state;
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(proto.ID))
        {
            if (ent.Comp.Suits.TryGetValue(parent.id, out state))
                return state;
        }
        return null;
    }

    /// <summary>vg13 attackby(): an allowed coat or hat goes on the rack if its place is free.</summary>
    private void OnInteractUsing(Entity<VgCoatRackComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        string? container = null;
        if (SuitState(ent, args.Used) != null)
            container = VgCoatRackComponent.SuitContainer;
        else if (Matches(args.Used, id => ent.Comp.Hats.Contains(id)))
            container = VgCoatRackComponent.HatContainer;
        if (container == null || Slot(ent, container).ContainedEntity != null)
            return;

        args.Handled = true;
        if (!_hands.TryDrop(args.User, args.Used) || !_container.Insert(args.Used, Slot(ent, container)))
            return;
        _popup.Self(args.User, Loc.GetString("vg-coatrack-place", ("item", args.Used), ("rack", ent.Owner)), null,
            PopupType.Small);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        UpdateVisuals(ent);
    }

    /// <summary>vg13 attack_hand(): the coat first, then the hat, into an empty hand or onto the floor.</summary>
    private void OnInteractHand(Entity<VgCoatRackComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        var item = Suit(ent) ?? Hat(ent);
        if (item is not { } taken)
            return;
        args.Handled = true;
        _popup.Self(args.User, Loc.GetString("vg-coatrack-take", ("item", taken), ("rack", ent.Owner)), null,
            PopupType.Small);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _transform.DropNextTo(taken, ent.Owner);
        if (_hands.GetActiveItem(args.User) == null)
            _hands.TryPickupAnyHand(args.User, taken);
        UpdateVisuals(ent);
    }

    /// <summary>vg13 Destroy(): what's on the rack drops when it's broken (a plain deletion takes it along).</summary>
    private void OnDestroyed(Entity<VgCoatRackComponent> ent, ref Content.Shared.Destructible.DestructionEventArgs args)
    {
        foreach (var id in new[] { VgCoatRackComponent.SuitContainer, VgCoatRackComponent.HatContainer })
        {
            if (_container.TryGetContainer(ent, id, out var container))
                _container.EmptyContainer(container, true);
        }
    }

    /// <summary>vg13 update_icon(): the coat's overlay, and the hat turned on its side on the hook.</summary>
    private void UpdateVisuals(Entity<VgCoatRackComponent> ent)
    {
        var suit = Suit(ent) is { } s ? SuitState(ent, s) ?? string.Empty : string.Empty;
        _appearance.SetData(ent, VgCoatRackVisuals.Suit, suit);

        _appearance.SetData(ent, VgCoatRackVisuals.Hat, Hat(ent) != null);
    }
}
