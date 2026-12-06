using Content.Shared.Atmos;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/machinery/portable_atmospherics/hydroponics (hydro_tray.dm, hydro_tray_process.dm): water, nutrient,
///     toxin, pest and weed levels out of 100, a planted line that ages a cycle every 15 s, and the reagents poured in
///     worked through every machinery tick. Run on the server; the client only draws <see cref="VgHydroTrayVisuals"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class VgHydroTrayComponent : Component
{
    public const float LevelMax = 100f;

    [DataField]
    public float WaterLevel = 100;

    [DataField]
    public float NutrientLevel = 100;

    [DataField]
    public float PestLevel;

    [DataField]
    public float WeedLevel;

    [DataField]
    public float ToxinLevel;

    [DataField]
    public bool ImproperLight;

    [DataField]
    public bool ImproperKpa;

    [DataField]
    public bool ImproperHeat;

    [DataField]
    public int MissingGas;

    /// <summary>The planted line; null when the tray is empty.</summary>
    [ViewVariables]
    public VgSeedData? Seed;

    /// <summary>The roundstart line <see cref="Seed"/> still is, until it diverges (vg13 check_for_divergence()).</summary>
    [DataField]
    public ProtoId<VgSeedPrototype>? SeedProto;

    [DataField]
    public bool Dead;

    /// <summary>0, or the harvest level the plant is ready at.</summary>
    [DataField]
    public int Harvest;

    [DataField]
    public float Age;

    [DataField]
    public bool Sampled;

    [DataField]
    public int GrowthLevel;

    [DataField]
    public float PlantHealth;

    [DataField]
    public float LastProduce;

    [DataField]
    public int SkipAging;

    [DataField]
    public int Pollination;

    [DataField]
    public bool Bees;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextCycle;

    /// <summary>vg13 cycledelay: 150 deciseconds between plant cycles.</summary>
    [DataField]
    public TimeSpan CycleDelay = TimeSpan.FromSeconds(15);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextProcess;

    /// <summary>vg13's machinery tick: reagents are worked through this often.</summary>
    [DataField]
    public TimeSpan ProcessDelay = TimeSpan.FromSeconds(2);

    /// <summary>Set to run a cycle on the next tick whatever the time (vg13 force_update).</summary>
    [DataField]
    public bool ForceUpdate;

    /// <summary>vg13 weed_coefficient: WEEDLEVEL_MAX / matter bin ratings / 5 (two tier-1 bins: 10).</summary>
    [DataField]
    public float WeedCoefficient = 10;

    /// <summary>vg13 internal_light_range: the capacitor rating.</summary>
    [DataField]
    public float InternalLightRange = 1;

    [DataField, AutoNetworkedField]
    public bool LightOn;

    /// <summary>vg13 closed_system: the lid seals the plant in its own air.</summary>
    [DataField, AutoNetworkedField]
    public bool LidClosed;

    [DataField]
    public bool DrawWarnings = true;

    /// <summary>vg13 is_soil: a plot of soil, with no sensors, lid or light.</summary>
    [DataField]
    public bool IsSoil;

    /// <summary>vg13 is_plastic: a plastic tray, with no sensors, lid or light, that wrenches apart.</summary>
    [DataField]
    public bool IsPlastic;

    /// <summary>
    ///     What an empty soil plot (dug up with a shovel) or plastic tray (wrenched apart) leaves (vg13 drop_stack()):
    ///     null for a machine tray.
    /// </summary>
    [DataField]
    public EntProtoId? Scrap;

    [DataField]
    public int ScrapAmount;

    /// <summary>vg13 do_after(user, src, 50): digging a plant out into a clay pot.</summary>
    [DataField]
    public TimeSpan TransplantDelay = TimeSpan.FromSeconds(5);

    /// <summary>Soil and plastic trays have no sensors, lid or light (vg13 is_soil || is_plastic).</summary>
    public bool Simple => IsSoil || IsPlastic;

    [DataField]
    public string? Label;

    [DataField]
    public string Solution = "tray";

    /// <summary>Litres of air the lid seals in, taken from the room as it shuts.</summary>
    [DataField]
    public float Volume = 20f;

    [DataField]
    public float TargetPressure = Atmospherics.OneAtmosphere;

    [DataField]
    public string TankSlotId = "vg_tray_tank";

    [ViewVariables]
    public GasMixture? Air;

    /// <summary>The air the tray last read (vg13 checks it each cycle), for examine.</summary>
    [ViewVariables]
    public float LastLight;

    [ViewVariables]
    public float LastTemperature = Atmospherics.T20C;

    [DataField]
    public SoundSpecifier LidCloseSound = new SoundPathSpecifier("/Audio/_VG/Machines/pressurehiss.ogg");

    [DataField]
    public SoundSpecifier LidOpenSound = new SoundPathSpecifier("/Audio/Machines/door_lock_off.ogg");

    [DataField]
    public SoundSpecifier LightSound = new SoundPathSpecifier("/Audio/Machines/button.ogg");

    [DataField]
    public SoundSpecifier ShovelSound = new SoundPathSpecifier("/Audio/_VG/Items/shovel.ogg");

    // What the client draws (vg13 update_icon()).
    [DataField, AutoNetworkedField]
    public VgHydroTrayVisuals Visuals = new();
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgHydroTrayVisuals
{
    /// <summary>The plant's RSI and state ("stage-3", "harvest", "dead"), or null for none.</summary>
    [DataField]
    public string? PlantRsi;

    [DataField]
    public string? PlantState;

    /// <summary>Drawn under the plant from the same RSI (vg13 visible_roots_in_hydro_tray).</summary>
    [DataField]
    public string? RootsState;

    /// <summary>waterlevel_0 to waterlevel_4.</summary>
    [DataField]
    public int Water;

    /// <summary>The toxin overlay's alpha, 0 to 255.</summary>
    [DataField]
    public byte ToxinAlpha;

    [DataField]
    public VgTrayAlerts Alerts;

    /// <summary>The tray is powered and working: its light can be on and its alerts lit.</summary>
    [DataField]
    public bool Powered = true;

    [DataField]
    public Color? Glow;

    [DataField]
    public float GlowRange;

    public VgHydroTrayVisuals Clone() => (VgHydroTrayVisuals) MemberwiseClone();

    public bool Same(VgHydroTrayVisuals o) =>
        PlantRsi == o.PlantRsi && PlantState == o.PlantState && RootsState == o.RootsState && Water == o.Water &&
        ToxinAlpha == o.ToxinAlpha && Alerts == o.Alerts && Powered == o.Powered && Glow == o.Glow &&
        MathHelper.CloseTo(GlowRange, o.GlowRange);
}

[Flags, Serializable, NetSerializable]
public enum VgTrayAlerts : byte
{
    None = 0,
    LowNutrient = 1 << 0,
    Alert = 1 << 1,
    LowWater = 1 << 2,
    Harvest = 1 << 3,
    LowHealth = 1 << 4,
}

/// <summary>vg13 gene groups (GENE_*), what a mutation acts on.</summary>
[Serializable, NetSerializable]
public enum VgPlantGene : byte
{
    Phytochemistry,
    Morphology,
    Bioluminescence,
    Ecology,
    Ecophysiology,
    Metabolism,
    Development,
    Xenophysiology,
}

/// <summary>What a reagent does in a tray beyond its levels (vg13 on_plant_life() overrides).</summary>
public enum VgPlantReagentKind : byte
{
    /// <summary>vg13 /datum/reagent/on_plant_life(): a unit a tick, adding its levels.</summary>
    Basic,

    /// <summary>A unit or more: 30% to mutate <see cref="VgPlantReagentPrototype.Gene"/>, then 50% to use a unit.</summary>
    Mutagen,

    /// <summary>Toxins +2, and 30% to mutate morphology, then 50% to use a unit.</summary>
    Radium,

    /// <summary>Basic, then the plant grows younger and 25% to mutate its ecophysiology.</summary>
    Clonexadone,

    /// <summary>0.1 a tick: nutrient, health, fewer pests, faster growth, more lifespan and endurance.</summary>
    Diethylamine,

    /// <summary>Nutrient, and 1% for each gene group to mutate; 5% to use a unit.</summary>
    Left4Zed,

    /// <summary>0.1 a tick: nutrient, some weeds and pests, more potency.</summary>
    RobustHarvest,

    /// <summary>Basic, then the plant dies.</summary>
    PlantBGone,
}

/// <summary>
///     vg13 plant_nutrition, plant_watering, plant_pests, plant_weeds, plant_toxins and plant_health of a reagent,
///     and its on_plant_life(), keyed by the reagent's id. Generated by Tools/_VG/botany/gen_plant_reagents.py.
/// </summary>
[Prototype("vgPlantReagent")]
public sealed partial class VgPlantReagentPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public float Nutrition;

    [DataField]
    public float Watering;

    [DataField]
    public float Pests;

    [DataField]
    public float Weeds;

    [DataField]
    public float Toxins;

    [DataField]
    public float Health;

    [DataField]
    public VgPlantReagentKind Kind = VgPlantReagentKind.Basic;

    [DataField]
    public VgPlantGene Gene;

    /// <summary>Metastable mutagen: only the plant's chemicals mutate.</summary>
    [DataField]
    public bool ChemicalOnly;

    /// <summary>Dexalin plus: always uses a unit when it mutates.</summary>
    [DataField]
    public bool AlwaysUse;
}

/// <summary>Sprite layer keys of a vg13 tray, drawn by the client from <see cref="VgHydroTrayVisuals"/>.</summary>
[Serializable, NetSerializable]
public enum VgHydroTrayLayers : byte
{
    Lights,
    Toxin,
    Water,
    LowHealth,
    Roots,
    Plant,
    LidBack,
    LidFront,
    LowNutrient,
    Alert,
    LowWater,
    Harvest,
}
