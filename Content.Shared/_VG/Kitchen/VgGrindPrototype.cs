using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     What vg13's All-In-One grinder makes of an item (reagentgrinder.dm <c>blend_items</c> and <c>juice_items</c>),
///     keyed by the SS14 entity prototype id and found through its parents, abstract ones included. Food, drinks and
///     pills need no entry: grinding pours out their reagents.
/// </summary>
[Prototype("vgGrind")]
public sealed partial class VgGrindPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Reagents added when ground: per sheet with <see cref="PerSheet"/>, once for anything else.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Grind = new();

    /// <summary>vg13 <c>/obj/item/stack/sheet</c>: ground a sheet at a time until the beaker is full.</summary>
    [DataField]
    public bool PerSheet;

    /// <summary>
    ///     Food ground into reagents made from its nutriment, times the factor (vg13's amounts of 0 and below).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Nutriment = new();

    /// <summary>
    ///     What vg13's mortar (mortar.dm <c>blend_items</c>) makes of it instead of <see cref="Grind"/>: a fixed amount,
    ///     once, where the grinder works from nutriment or doesn't take it (soda cans).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Mortar = new();

    /// <summary>The reagent juicing makes.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? Juice;

    /// <summary>A fixed juice amount; 0 is vg13's get_juice_amount(): 5 * sqrt(potency), or 5 for non-produce.</summary>
    [DataField]
    public float JuiceAmount;
}
