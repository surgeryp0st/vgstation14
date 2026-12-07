using Content.Server.Hands.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Inventory;
using Content.Shared.PDA;

namespace Content.Server._VG.Economy;

public sealed partial class VgEconomySystem
{
    [Dependency] private HandsSystem _cardHands = default!;
    [Dependency] private InventorySystem _cardInventory = default!;

    /// <summary>The ID card an item is, or the one in a PDA.</summary>
    public EntityUid? CardOf(EntityUid item)
    {
        if (HasComp<IdCardComponent>(item))
            return item;
        return TryComp<PdaComponent>(item, out var pda) ? pda.ContainedId : null;
    }

    /// <summary>vg13's get_card: the card in the active hand, else the worn one.</summary>
    public EntityUid? GetCard(EntityUid user)
    {
        if (_cardHands.GetActiveItem(user) is { } held && CardOf(held) is { } heldCard)
            return heldCard;
        return _cardInventory.TryGetSlotEntity(user, "id", out var worn) ? CardOf(worn.Value) : null;
    }
}
