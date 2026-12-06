using Robust.Shared.GameStates;

namespace Content.Shared._VG.Economy;

/// <summary>
/// vg13's credit chips (<c>/obj/item/weapon/spacecash</c>): each chip in the stack is worth <see cref="Worth"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgCashComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Worth = 1;
}

public enum VgCoinSide : byte
{
    Heads,
    Tails,
    Side,
}

/// <summary>
/// Not a coin, but a vending machine's coin slot takes it (vg13 vending.dm accepted_coins: the Choco-Coin).
/// </summary>
[RegisterComponent]
public sealed partial class VgCoinSlotTokenComponent : Component;

/// <summary>
/// vg13's coins (<c>/obj/item/weapon/coin</c>): flipped in hand or thrown, and taken by vending machine coin slots.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgCoinComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgCoinSide Side = VgCoinSide.Heads;
}
