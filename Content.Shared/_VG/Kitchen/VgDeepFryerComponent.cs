using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/machinery/cooking/deepfryer (cooking_machines.dm): a vat of 400 units, mapped with 300 of corn oil at
///     170 C. Powered, it heats its oil toward 170 C every machinery tick. Food put in (with 50 units of oil or more)
///     fries for 17 s and comes out "deep fried", oil-coloured and at least 100 C, with some of the vat's reagents in it.
///     Reagent containers pour in instead; a click while frying takes the food back out.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDeepFryerComponent : Component
{
    [DataField]
    public string Solution = "fryer";

    [DataField]
    public string Container = "vg_fryer_ingredient";

    /// <summary>vg13 fry_reagent_temp: T0C + 170.</summary>
    [DataField]
    public float FryTemperature = 443.15f;

    /// <summary>vg13 active_power_usage * 0.9 * SS_WAIT_MACHINERY: joules into the oil a machinery tick.</summary>
    [DataField]
    public float HeatPerTick = 900f;

    /// <summary>vg13 cookTime 170 (deciseconds).</summary>
    [DataField]
    public TimeSpan CookTime = TimeSpan.FromSeconds(17);

    /// <summary>vg13 DEEPFRY_MINOIL.</summary>
    [DataField]
    public float MinOil = 50f;

    /// <summary>vg13 COOKTEMP_READY: T0C + 100.</summary>
    [DataField]
    public float ReadyTemperature = 373.15f;

    [ViewVariables]
    public TimeSpan? CookEnd;

    [ViewVariables]
    public TimeSpan NextTick;
}

/// <summary>Something that came out of a deep fryer: vg13 apply_color(ingredient, "#FFAD33").</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgDeepFriedComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#FFAD33");
}

[Serializable, NetSerializable]
public enum VgDeepFryerVisuals : byte
{
    /// <summary>fryer_off, fryer_on (frying) or fryer_empty (under 50 units of oil).</summary>
    State,
}

/// <summary>vg13 flush_reagents(): emptying a machine that cooks in reagents.</summary>
[Serializable, NetSerializable]
public sealed partial class VgFlushReagentsDoAfterEvent : SimpleDoAfterEvent;
