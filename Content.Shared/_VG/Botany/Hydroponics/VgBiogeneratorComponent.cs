using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/machinery/biogenerator (biogenerator.dm): grown produce goes in, up to 20; activating it turns their
///     nutriment into biomass points, spent on <see cref="VgBiogenRecipePrototype"/> products. Server-side; the
///     client draws <see cref="IconState"/> and the window.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class VgBiogeneratorComponent : Component
{
    [DataField]
    public string Container = "vg_biogenerator";

    [DataField]
    public string BeakerSlot = "beaker_slot";

    /// <summary>vg13: produce it holds.</summary>
    [DataField]
    public int Capacity = 20;

    /// <summary>vg13 points: biomass.</summary>
    [DataField]
    public float Points;

    /// <summary>vg13 biomass_coefficient (3 per micro-laser rating; three tier 1 lasers).</summary>
    [DataField]
    public float BiomassCoefficient = 9;

    /// <summary>vg13 speed_coefficient (2 / manipulator ratings; two tier 1 manipulators).</summary>
    [DataField]
    public float SpeedCoefficient = 1;

    [DataField]
    public VgBiogeneratorMenu Menu = VgBiogeneratorMenu.Menu;

    /// <summary>While set, it's processing: biomass until then, or a product (<see cref="PendingRecipe"/>).</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ProcessingEnd;

    [DataField]
    public ProtoId<VgBiogenRecipePrototype>? PendingRecipe;

    [DataField]
    public int PendingAmount;

    [DataField, AutoNetworkedField]
    public string IconState = "biogen-stand";
}

[Serializable, NetSerializable]
public enum VgBiogeneratorMenu : byte
{
    Menu,
    NoPoints,
    Complete,
    Void,
}

[Serializable, NetSerializable]
public enum VgBiogeneratorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgBiogeneratorState(bool processing, float points, VgBiogeneratorMenu menu, bool hasBeaker, bool hasProduce)
    : BoundUserInterfaceState
{
    public readonly bool Processing = processing;
    public readonly float Points = points;
    public readonly VgBiogeneratorMenu Menu = menu;
    public readonly bool HasBeaker = hasBeaker;
    public readonly bool HasProduce = hasProduce;
}

[Serializable, NetSerializable]
public enum VgBiogeneratorAction : byte
{
    Activate,
    Detach,
    Eject,
    Menu,
}

[Serializable, NetSerializable]
public sealed class VgBiogeneratorActionMessage(VgBiogeneratorAction action) : BoundUserInterfaceMessage
{
    public readonly VgBiogeneratorAction Action = action;
}

[Serializable, NetSerializable]
public sealed class VgBiogeneratorCreateMessage(string recipe, int amount) : BoundUserInterfaceMessage
{
    public readonly string Recipe = recipe;
    public readonly int Amount = amount;
}

/// <summary>vg13 /datum/biogen_recipe: something the biogenerator makes, a reagent into its beaker or an item.</summary>
[Prototype("vgBiogenRecipe")]
public sealed partial class VgBiogenRecipePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Category;

    /// <summary>vg13 order in typesof(): where it sits in the window.</summary>
    [DataField]
    public int Order;

    [DataField]
    public float Cost;

    [DataField]
    public int AmountPerUnit = 1;

    /// <summary>Batch sizes offered besides 1.</summary>
    [DataField]
    public List<int> OtherAmounts = new();

    [DataField]
    public ProtoId<ReagentPrototype>? Reagent;

    [DataField]
    public EntProtoId? Result;
}
