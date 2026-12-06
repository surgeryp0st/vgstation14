using Content.Shared.Chemistry.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 snacks dip (FOOD_DIPPABLE): a unit taken from an open container, added to the next bite. See
///     <see cref="VgDippingSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgDipComponent : Component
{
    [ViewVariables]
    public Solution Dip = new() { MaxVolume = 1 };
}

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/dipping_sauce: 30 units of dipping sauce, 3 of which go into each
///     snack dipped in it. Not eaten itself.
/// </summary>
[RegisterComponent]
public sealed partial class VgDippingSauceComponent : Component
{
    /// <summary>vg13 dip_message, said 30% of the time.</summary>
    [DataField]
    public LocId? DipMessage;

    [DataField]
    public string Solution = "food";

    [DataField]
    public float Amount = 3;
}

/// <summary>
///     vg13 /obj/item/weapon/chipbasket: ten tortilla chips; a hand takes one at random, chips go back in, and an empty
///     one is picked up.
/// </summary>
[RegisterComponent]
public sealed partial class VgChipBasketComponent : Component
{
    [DataField]
    public EntProtoId Chip = "VgFoodTortillachip";

    [DataField]
    public int Capacity = 10;

    [DataField]
    public int StartingChips = 10;

    [DataField]
    public string Container = "vg_chips";
}
