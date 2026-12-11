using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/cooking/icemachine (icecreamvat.dm), the Cream-Master Deluxe: it holds 500 units of a random
///     soda, a random liqueur, cream, ice, nutriment and sprinkles (51 of each), none of which react. Its menu moves
///     reagents from a small beaker put in it, or its own soda, alcohol, cream and ice, into the next ice cream (up to
///     30 units), then dispenses a cone or chocolate cone for 5 nutriment. Ice cream used on it gets sprinkles.
///     Server-side.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgIcecreamVatComponent : Component
{
    /// <summary>vg13 reagents (500 units).</summary>
    [DataField]
    public string Solution = "vat";

    /// <summary>vg13 to_add (30 units): what goes into the next ice cream.</summary>
    [DataField]
    public string ToAdd = "to_add";

    [DataField]
    public string BeakerSlot = "vg_icecream_beaker";

    [DataField]
    public List<string> Sodas = new() { "Cola", "DrGibb", "SpaceUp", "SpaceMountainWind" };

    [DataField]
    public List<string> Alcohols = new() { "CoffeeLiqueur", "Vodka", "Rum", "Gin" };

    [DataField]
    public List<string> Stock = new() { "Cream", "Ice", "Nutriment", "sprinkles" };

    /// <summary>vg13 generate_icecream_reagents(51).</summary>
    [DataField]
    public float StockAmount = 51;

    [DataField]
    public EntProtoId Cone = "VgFoodIcecreamIcecreamcone";

    [DataField]
    public EntProtoId Cup = "VgFoodIcecreamIcecreamcup";
}

/// <summary>vg13 ice cream: drawn with an "icecream_color" layer in the colour of its reagents.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgIcecreamComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}

/// <summary>vg13 Topic()'s links; the VGUI action is the name in lower case.</summary>
public enum VgIcecreamVatAction : byte
{
    /// <summary>Beaker to the vat (a reagent it has) or the ice cream.</summary>
    Add,
    /// <summary>The ice cream's reagent back to the beaker, or the vat.</summary>
    Remove,
    Eject,
    Soda,
    Alcohol,
    Cream,
    Ice,
    /// <summary>The "Chocolate Cone" link: vg13's icecreamcup.</summary>
    Cup,
    Cone,
}
