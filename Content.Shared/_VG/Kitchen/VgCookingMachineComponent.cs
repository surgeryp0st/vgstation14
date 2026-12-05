using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/cooking (cooking_machines.dm) other than the deep fryer: one ingredient goes in and, after
///     <see cref="CookTime"/>, comes out as something else. The Ez-bake oven, candy machine and still make a custom
///     dish of the player's choice (<see cref="Choices"/>) with the ingredient in it; the cereal maker makes a box of
///     it; the grill grills it; the confectionator makes a sugar copy of it; the food press is set to one of those.
///     Server-side; the client draws <see cref="VgCookingMachineVisuals.State"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class VgCookingMachineComponent : Component
{
    [DataField]
    public string Container = "vg_cook_ingredient";

    [DataField]
    public VgCookMode Mode = VgCookMode.Make;

    /// <summary>vg13 foodChoices: what <see cref="VgCookMode.Make"/> can make (custom dishes or bottles).</summary>
    [DataField]
    public List<EntProtoId> Choices = new();

    /// <summary>vg13 food press modes: the player sets one by clicking it.</summary>
    [DataField]
    public List<VgCookPressMode> PressModes = new();

    [DataField]
    public int PressMode;

    /// <summary>vg13 cookTime (deciseconds / 10).</summary>
    [DataField]
    public TimeSpan CookTime = TimeSpan.FromSeconds(15);

    /// <summary>vg13 recursive_ingredients: custom food can go in.</summary>
    [DataField]
    public bool Recursive;

    /// <summary>The still takes only grown things.</summary>
    [DataField]
    public bool GrownOnly;

    /// <summary>
    ///     vg13 spit: cooks only over a lit campfire, and its food comes out "rotisserie" rather than "grilled".
    /// </summary>
    [DataField]
    public bool Spit;

    /// <summary>
    ///     vg13 foodNesting checks: an ingredient named with one of these is refused with <see cref="NestedMessage"/>
    ///     (the choices' names are checked too for <see cref="VgCookMode.Make"/> machines that set it).
    /// </summary>
    [DataField]
    public List<VgCookNested> Nested = new();

    [DataField]
    public LocId? NestedChoicesMessage;

    /// <summary>vg13 cooks_in_reagents: reagents poured in go into the food (max(5, w_class * 5) units shared).</summary>
    [DataField]
    public string? Solution;

    /// <summary>The confectionator's CONFECTIONATOR_MINSUGAR: it won't start with less in it.</summary>
    [DataField]
    public float MinReagent;

    [DataField]
    public LocId? NotEnoughMessage;

    /// <summary>vg13 cooking_temperature: what comes out is at least this hot (0 for the still).</summary>
    [DataField]
    public float CookTemperature = 589.15f;

    [DataField]
    public SoundSpecifier? CookSound = new SoundPathSpecifier("/Audio/_VG/Machines/ding.ogg");

    /// <summary>Played as it starts (the confectionator's juicer).</summary>
    [DataField]
    public SoundSpecifier? StartSound;

    [DataField]
    public string OffState = "oven_off";

    [DataField]
    public string OnState = "oven_on";

    [DataField]
    public string? EmptyState;

    [ViewVariables]
    public bool Active;

    /// <summary>vg13 on_cook_start(): a frying pan cooking on top (<see cref="VgCooktopComponent"/>) keeps it busy and lit.</summary>
    [ViewVariables]
    public bool CooktopActive;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CookEnd;

    /// <summary>The grill browns the food a third and two thirds of the way through.</summary>
    [ViewVariables]
    public int Stage;

    /// <summary>What the player was asked to choose for, while the choice window is open.</summary>
    [ViewVariables]
    public EntityUid? PendingItem;

    [ViewVariables]
    public EntityUid? PendingUser;
}

/// <summary>What an ingredient in a cooking machine was chosen to become.</summary>
[RegisterComponent]
public sealed partial class VgCookingChoiceComponent : Component
{
    [DataField]
    public string Choice = string.Empty;
}

[Serializable, NetSerializable]
public enum VgCookMode : byte
{
    /// <summary>A custom dish or bottle of the player's choice, with the ingredient in it.</summary>
    Make,
    /// <summary>vg13 makeCereal(): a box of "[ingredient] cereal".</summary>
    Cereal,
    /// <summary>vg13 grill: the ingredient itself, browned, with 10 nutriment more, named "grilled".</summary>
    Grill,
    /// <summary>vg13 confectionator: a sugar copy; the ingredient comes back out.</summary>
    Sugar,
}

[DataDefinition]
public sealed partial class VgCookNested
{
    [DataField(required: true)]
    public string Word = string.Empty;

    [DataField(required: true)]
    public LocId Message;
}

[DataDefinition]
public sealed partial class VgCookPressMode
{
    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public VgCookMode Mode = VgCookMode.Make;

    [DataField]
    public List<EntProtoId> Choices = new();
}

/// <summary>vg13 makeCereal(): the box draws the ingredient at 70% on top of itself.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgFoodCopyComponent : Component
{
    /// <summary>The prototype drawn.</summary>
    [DataField, AutoNetworkedField]
    public string? Proto;

    /// <summary>Drawn over the base sprite at this scale (the cereal box), or instead of it at 1.</summary>
    [DataField, AutoNetworkedField]
    public float Scale = 1f;

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>Replace the base sprite (the confectionator's sugar copy) rather than draw on top of it.</summary>
    [DataField, AutoNetworkedField]
    public bool Replace;
}

[Serializable, NetSerializable]
public enum VgCookingMachineVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum VgCookingMachineUiKey : byte
{
    Key,
}

/// <summary>vg13 input("Select production.") or the food press's alert(): a list of choices.</summary>
[Serializable, NetSerializable]
public sealed class VgCookingMachineState(string title, List<string> ids, List<string> labels) : BoundUserInterfaceState
{
    public string Title = title;
    public List<string> Ids = ids;
    public List<string> Labels = labels;
}

[Serializable, NetSerializable]
public sealed class VgCookingMachineChoiceMessage(string id) : BoundUserInterfaceMessage
{
    public string Id = id;
}

/// <summary>
///     vg13 /obj/machinery/oven: a powered oven that a reagent container (a cooking vessel, a beaker) goes into; it
///     turns on as one goes in and heats it toward a human-safe temperature until clicked off, and clicking the cold
///     oven takes it back out. Slamming a grabbed head in it hurts, and burns while it's on.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class VgOvenComponent : Component
{
    [DataField]
    public string Container = "vg_oven";

    [DataField]
    public bool On;

    /// <summary>vg13 active_power_usage * 0.9 * SS_WAIT_MACHINERY: joules a machinery tick.</summary>
    [DataField]
    public float HeatPerTick = 9000f;

    /// <summary>vg13 COOKTEMP_HUMANSAFE.</summary>
    [DataField]
    public float Limit = 359.15f;

    /// <summary>vg13 source_temperature: T0C + 180, for the burn of a slammed head.</summary>
    [DataField]
    public float SourceTemperature = 453.15f;

    [DataField]
    public float IdleLoad = 200f;

    [DataField]
    public float ActiveLoad = 5000f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}

[Serializable, NetSerializable]
public enum VgOvenVisuals : byte
{
    On,
}

[Serializable, NetSerializable]
public sealed partial class VgOvenSlamDoAfterEvent : SimpleDoAfterEvent;
