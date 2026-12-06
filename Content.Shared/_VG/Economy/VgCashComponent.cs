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
/// vg13's coins (<c>/obj/item/weapon/coin</c>): flipped in hand or thrown, and taken by vending machine coin slots.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgCoinComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgCoinSide Side = VgCoinSide.Heads;
}
