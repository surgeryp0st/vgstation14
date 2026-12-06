using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Nutrition;

/// <summary>
///     vg13 drinks whose New() picks one of several flavours (Groans Soda, Filk, Grifeo, the vending tea): the name,
///     description, icon and extra contents are rolled when the drink is made. The machine lists it under the
///     prototype's name, as vg13's does.
/// </summary>
[RegisterComponent]
public sealed partial class VgRandomFlavorComponent : Component
{
    [DataField]
    public string Solution = "drink";

    [DataField(required: true)]
    public List<VgDrinkFlavor> Flavors = new();
}

[DataDefinition]
public sealed partial class VgDrinkFlavor
{
    /// <summary>The drink's name with this flavour; the prototype's when null.</summary>
    [DataField]
    public string? Name;

    [DataField]
    public string? Description;

    /// <summary>Added on top of what the prototype's solution starts with.</summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> Reagents = new();
}

/// <summary>Appearance key: the index of the flavour rolled, for a GenericVisualizer to pick the icon by.</summary>
[Serializable, NetSerializable]
public enum VgFlavorVisuals : byte
{
    Flavor,
}
