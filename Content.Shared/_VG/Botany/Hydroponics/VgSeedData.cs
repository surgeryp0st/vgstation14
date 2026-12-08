using Content.Shared.Atmos;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     One chemical a vg13 plant grows (seed.chems): <see cref="Amount"/> units, plus potency / <see cref="Divisor"/>
///     (rounded) when the divisor is set.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgSeedChem
{
    [DataField(required: true)]
    public ProtoId<ReagentPrototype> Reagent;

    [DataField]
    public float Amount = 1;

    /// <summary>0: the amount doesn't grow with potency.</summary>
    [DataField]
    public float Divisor;
}

/// <summary>
///     vg13 /datum/seed: a plant line's genes. Roundstart lines are <see cref="VgSeedPrototype"/>s; a mutated or modified
///     line is a copy (vg13 diverge()) carried on its tray, seed packets and produce.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class VgSeedData
{
    // Tracking.
    /// <summary>vg13 name: the line's key. Roundstart lines use their prototype id; new lines a number.</summary>
    [DataField]
    public string Name = string.Empty;

    [DataField]
    public string SeedName = string.Empty;

    [DataField]
    public string SeedNoun = "seeds";

    [DataField]
    public string DisplayName = string.Empty;

    [DataField]
    public bool Plural;

    /// <summary>vg13 roundstart: the line hasn't diverged, so it shows no variety number.</summary>
    [DataField]
    public bool Roundstart = true;

    [DataField]
    public bool Mysterious;

    [DataField]
    public int Uid;

    // Output.
    [DataField]
    public List<EntProtoId> Products = new();

    /// <summary>Seed ids this line can mutate into (vg13 mutate_species()).</summary>
    [DataField]
    public List<string> Mutants = new();

    [DataField]
    public List<VgSeedChem> Chems = new();

    [DataField]
    public Dictionary<Gas, float> ConsumeGasses = new();

    [DataField]
    public Dictionary<Gas, float> ExudeGasses = new();

    // Tolerances.
    [DataField]
    public float NutrientConsumption = 10;

    [DataField]
    public float FluidConsumption = 3;

    [DataField]
    public float IdealHeat = 293;

    [DataField]
    public float HeatTolerance = 20;

    [DataField]
    public float IdealLight = 7;

    [DataField]
    public float LightTolerance = 5;

    [DataField]
    public float ToxinAffinity = 4;

    [DataField]
    public float LowKpaTolerance = 25;

    [DataField]
    public float HighKpaTolerance = 200;

    [DataField]
    public float PestTolerance = 50;

    [DataField]
    public float WeedTolerance = 50;

    // General traits.
    [DataField]
    public float Endurance = 100;

    [DataField]
    public float Yield;

    [DataField]
    public float Lifespan;

    [DataField]
    public float Maturation;

    [DataField]
    public int MaturationMax = 1;

    [DataField]
    public float Production;

    [DataField]
    public int GrowthStages = 6;

    /// <summary>0: harvested once; 1: fruits again; 2: harvests itself.</summary>
    [DataField]
    public int HarvestRepeat;

    [DataField]
    public float Potency = 1;

    /// <summary>0: stays in its tray; 1: creepers; 2: vines.</summary>
    [DataField]
    public int Spread;

    /// <summary>1: never mutates; -1: highly mutable.</summary>
    [DataField]
    public int Immutable;

    [DataField]
    public float AlterTemp;

    /// <summary>1: eats weeds and pests; 2: eats small animals too.</summary>
    [DataField]
    public int Voracious;

    [DataField]
    public bool Hematophage;

    [DataField]
    public bool Thorny;

    [DataField]
    public bool Stinging;

    [DataField]
    public bool Ligneous;

    [DataField]
    public bool Teleporting;

    /// <summary>1: splatters when thrown; 2: slippery too.</summary>
    [DataField]
    public int Juicy;

    [DataField]
    public bool NoReact;

    [DataField]
    public bool GasAbsorb;

    // Cosmetics.
    /// <summary>vg13 plant_dmi: the RSI with the growth stages, harvest, dead, produce and seed packet states.</summary>
    [DataField]
    public ResPath PlantRsi = new("/Textures/_VG/obj/hydroponics/apple.rsi");

    [DataField]
    public string ProduceState = "produce";

    [DataField]
    public bool Biolum;

    [DataField]
    public Color? BiolumColour;

    [DataField]
    public bool VisibleRoots;

    /// <summary>
    ///     vg13 splat_type: the mess its produce leaves when it splatters (a fruit smudge when unset).
    /// </summary>
    [DataField]
    public EntProtoId? SplatType;

    /// <summary>vg13 products_per_maturation_level: from the second harvest level on, what each level gives.</summary>
    [DataField]
    public List<List<EntProtoId>> ProductsPerMaturationLevel = new();

    /// <summary>vg13 large: whether it needs a large clay pot.</summary>
    [DataField]
    public bool Large = true;

    /// <summary>vg13 constrained: drawn with its -constrained states under a shut lid.</summary>
    [DataField]
    public bool Constrained;

    // vg13 seed_mobs.dm: lines that harvest into mobs.
    /// <summary>vg13 product_requires_player: a harvested mob asks the ghosts for a player.</summary>
    [DataField]
    public bool ProductRequiresPlayer;

    /// <summary>vg13 product_kill_inactive: a mob nobody took dies after 67.5 s, leaving seeds.</summary>
    [DataField]
    public bool ProductKillInactive = true;

    /// <summary>vg13 mob_drop: the packet such a mob leaves; a packet of this line when null.</summary>
    [DataField]
    public EntProtoId? MobDrop;

    public VgSeedData Clone()
    {
        var copy = (VgSeedData) MemberwiseClone();
        copy.Products = new(Products);
        copy.Mutants = new(Mutants);
        copy.Chems = Chems.ConvertAll(c => new VgSeedChem { Reagent = c.Reagent, Amount = c.Amount, Divisor = c.Divisor });
        copy.ConsumeGasses = new(ConsumeGasses);
        copy.ExudeGasses = new(ExudeGasses);
        copy.ProductsPerMaturationLevel = ProductsPerMaturationLevel.ConvertAll(l => new List<EntProtoId>(l));
        return copy;
    }
}

/// <summary>
///     A vg13 roundstart plant line (seeds.dm /datum/seed/...). Generated by Tools/_VG/botany/gen_seeds.py.
/// </summary>
[Prototype("vgSeed")]
public sealed partial class VgSeedPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [IncludeDataField]
    public VgSeedData Seed = new();
}
