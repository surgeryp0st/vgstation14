using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13's per-reagent mob behaviour (<c>on_mob_life</c>, <c>on_overdose</c>, <c>custom_metabolism</c>), keyed by the
///     id of the <c>reagent</c> prototype it belongs to. The reagent itself stays an ordinary SS14 reagent so SS14's
///     solution and reaction engine keeps working. vg13 subtypes (<c>/datum/reagent/dermaline/kathalai</c>) inherit
///     their parent's entry through <c>parent</c>.
/// </summary>
[Prototype]
public sealed partial class VgReagentPrototype : IPrototype, IInheritingPrototype
{
    /// <summary>
    ///     vg13 REAGENTS_METABOLISM.
    /// </summary>
    public const float DefaultMetabolism = 0.2f;

    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<VgReagentPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>
    ///     vg13 custom_metabolism: units removed from the body per Life() tick.
    /// </summary>
    [DataField]
    public float Metabolism = DefaultMetabolism;

    /// <summary>
    ///     vg13 CHEMFLAG_NOTREMOVABLE (thallium): charcoal doesn't take it out and it doesn't come up with vomit.
    /// </summary>
    [DataField]
    public bool NotRemovable;

    /// <summary>
    ///     vg13 overdose_am: overdosing starts at this many units in the body. 0 for never.
    /// </summary>
    [DataField]
    public float OverdoseAmount;

    /// <summary>
    ///     vg13 overdose_tick: overdosing starts after this many Life() ticks in the body. 0 for never.
    /// </summary>
    [DataField]
    public int OverdoseTick;

    /// <summary>
    ///     vg13 pain_resistance: how much of the pain the mob feels this takes away while in the body.
    /// </summary>
    [DataField]
    public float PainResistance;

    /// <summary>
    ///     vg13 sport: the sportiness of everything in the blood multiplied together shows on a treadmill and, at 5 or
    ///     more, counts as a level of strength (get_strength()). SPORTINESS_NONE is 1.
    /// </summary>
    [DataField]
    public float Sport = 1;

    /// <summary>
    ///     vg13 HYPERZINES (hyperzine, cocaine, liquid PCP, methamphetamine): with one in the blood a carbon ignores
    ///     the slowdown of damage, pain, hunger, cold, bad legs and bare feet, and what its clothes and load slow it
    ///     by is cut to 40% (never faster than unladen).
    /// </summary>
    [DataField]
    public bool Hyperzine;

    /// <summary>
    ///     vg13 say(): a /datum/reagent/hyperzine in the blood takes the spaces, commas, semicolons and dashes out of
    ///     what the mob says, unless its data is "no motor mouth" (methamphetamine).
    /// </summary>
    [DataField]
    public bool MotorMouth;

    /// <summary>
    ///     vg13 nutriment_factor: nutrition added every Life() tick the reagent is in the body.
    /// </summary>
    [DataField]
    public float NutrimentFactor;

    /// <summary>
    ///     vg13 adj_temp: every Life() tick the body warms (positive) or cools (negative) by this times
    ///     TEMPERATURE_DAMAGE_COEFFICIENT, up to <see cref="MaxTempAdj"/> away from 310 K. 0 lets how hot or cold the
    ///     reagent was eaten or drunk decide (<see cref="VgMetabolismComponent.ConsumedTemperature"/>).
    /// </summary>
    [DataField]
    public float AdjTemp;

    /// <summary>
    ///     vg13 max_temp_adj: how far from 310 K <see cref="AdjTemp"/> can take the body. Unset is the size of
    ///     <see cref="AdjTemp"/>.
    /// </summary>
    [DataField]
    public float? MaxTempAdj;

    /// <summary>
    ///     vg13 on_mob_life(), every Life() tick the reagent is in the body.
    /// </summary>
    [DataField]
    public List<VgReagentEffect> Effects = new();

    /// <summary>
    ///     vg13 on_overdose(), every Life() tick while overdosing.
    /// </summary>
    [DataField]
    public List<VgReagentEffect> OverdoseEffects = new();
}
