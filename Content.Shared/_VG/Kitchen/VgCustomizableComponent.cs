using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /food/snacks/customizable (customizables.dm): a dish built from the snacks put into it, named for them
///     ("tomato and cheese sandwich") and drawn with a filling layer coloured by them. Server-side; the client draws
///     <see cref="Fillings"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgCustomizableComponent : Component
{
    [DataField]
    public string Container = "vg_ingredients";

    /// <summary>The solution the ingredients' reagents go into ("drink" for the still's bottles).</summary>
    [DataField]
    public string Solution = "food";

    /// <summary>vg13 customizable bottles draw their filling at 80% opacity.</summary>
    [DataField]
    public float FillingAlpha = 1f;

    /// <summary>vg13 initial(icon_state): its "_filling" and "_top" states are named after it.</summary>
    [DataField, AutoNetworkedField]
    public string BaseState = string.Empty;

    /// <summary>vg13 ingMax: how many snacks it takes (the global ingredientLimit of 10 caps it too).</summary>
    [DataField]
    public int IngMax = 100;

    /// <summary>vg13 stackIngredients: each ingredient is its own filling layer, stacked 2 px higher each time.</summary>
    [DataField]
    public bool Stack;

    /// <summary>vg13 addTop: a "_top" layer goes on top of the fillings (a burger's top bun, a sandwich's slice).</summary>
    [DataField, AutoNetworkedField]
    public bool AddTop;

    /// <summary>vg13 fullyCustom: something on a plate, drawn as the snack itself.</summary>
    [DataField]
    public bool FullyCustom;

    /// <summary>The ingredients' names, in order, for vg13 updateName().</summary>
    [DataField]
    public List<string> Names = new();

    [DataField, AutoNetworkedField]
    public List<VgCustomFilling> Fillings = new();

    /// <summary>vg13 fullyCustom icon_state = the snack's plate_icon.</summary>
    [DataField, AutoNetworkedField]
    public string? PlateState;
}

/// <summary>
///     A layer of a custom dish: its "_filling" state tinted <see cref="Color"/>, or for something on a plate the
///     snack itself, drawn from its prototype's sprite (<see cref="Proto"/>).
/// </summary>
[Serializable, NetSerializable, DataDefinition]
public sealed partial class VgCustomFilling
{
    [DataField]
    public Color Color = Color.White;

    [DataField]
    public int OffsetX;

    [DataField]
    public int OffsetY;

    [DataField]
    public string? Proto;
}

/// <summary>vg13 handle_customizable_addition(): putting a snack on this starts a <see cref="Result"/> with it.</summary>
[RegisterComponent]
public sealed partial class VgCustomizableStarterComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Result;
}

/// <summary>vg13 plate_icon: the plate a snack's drawn on when it's put on one (fullycustom otherwise).</summary>
[RegisterComponent]
public sealed partial class VgPlateIconComponent : Component
{
    [DataField(required: true)]
    public string State = "fullycustom";
}
