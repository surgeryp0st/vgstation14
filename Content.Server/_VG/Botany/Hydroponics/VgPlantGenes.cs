using Content.Shared._VG.Botany.Hydroponics;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>vg13 /datum/seed get_gene() and apply_gene() (seed_datums.dm), used by the gene machines.</summary>
public static class VgPlantGenes
{
    /// <summary>vg13 get_gene(): the group's values, as a copy of the line.</summary>
    public static VgPlantGeneSample Get(VgSeedData seed, VgPlantGene gene) =>
        new() { Gene = gene, Values = seed.Clone() };

    /// <summary>vg13 mix(a, b, x).</summary>
    private static float Mix(float a, float b, float x) => a * (1 - x) + b * x;

    /// <summary>vg13 round(x, 0.1).</summary>
    private static float Round(float x) => MathF.Round(x * 10, MidpointRounding.AwayFromZero) / 10;

    /// <summary>vg13 apply_gene(): splices the gene's values into the line or purges the line's with them.</summary>
    public static void Apply(VgSeedData seed, VgPlantGeneSample sample, VgGeneGunMode mode, IRobustRandom random)
    {
        if (seed.Immutable > 0)
            return;

        var g = sample.Values;
        var purge = mode == VgGeneGunMode.Purge;
        float R() => random.Next(40, 61) / 100f;

        switch (sample.Gene)
        {
            case VgPlantGene.Phytochemistry:
                if (purge)
                    seed.Chems.Clear();
                foreach (var chem in g.Chems)
                {
                    seed.Chems.RemoveAll(c => c.Reagent == chem.Reagent);
                    seed.Chems.Add(new VgSeedChem { Reagent = chem.Reagent, Amount = chem.Amount, Divisor = chem.Divisor });
                }

                seed.Potency = purge ? g.Potency : Round(Mix(g.Potency, seed.Potency, R()));
                break;

            case VgPlantGene.Morphology:
                if (g.Products.Count > 0)
                {
                    if (purge)
                        seed.Products.Clear();
                    foreach (var product in g.Products)
                    {
                        if (!seed.Products.Contains(product))
                            seed.Products.Add(product);
                    }
                }

                if (purge)
                {
                    seed.Thorny = g.Thorny;
                    seed.Stinging = g.Stinging;
                    seed.Ligneous = g.Ligneous;
                    seed.Juicy = g.Juicy;
                }
                else
                {
                    seed.Thorny |= g.Thorny;
                    seed.Stinging |= g.Stinging;
                    seed.Ligneous |= g.Ligneous;
                    seed.Juicy = Math.Max(g.Juicy, seed.Juicy);
                }

                break;

            case VgPlantGene.Bioluminescence:
                if (purge)
                {
                    seed.Biolum = g.Biolum;
                    seed.BiolumColour = g.BiolumColour;
                }
                else
                {
                    seed.Biolum |= g.Biolum;
                    // vg13 BlendRGB(): a missing colour counts as white.
                    var a = g.BiolumColour ?? Color.White;
                    var b = seed.BiolumColour ?? Color.White;
                    var x = R();
                    seed.BiolumColour = new Color(Mix(a.R, b.R, x), Mix(a.G, b.G, x), Mix(a.B, b.B, x));
                }

                break;

            case VgPlantGene.Ecology:
                if (purge)
                {
                    seed.IdealHeat = g.IdealHeat;
                    seed.HeatTolerance = g.HeatTolerance;
                    seed.IdealLight = g.IdealLight;
                    seed.LightTolerance = g.LightTolerance;
                    seed.LowKpaTolerance = g.LowKpaTolerance;
                    seed.HighKpaTolerance = g.HighKpaTolerance;
                }
                else
                {
                    seed.IdealHeat = MathF.Ceiling(Mix(g.IdealHeat, seed.IdealHeat, R()));
                    seed.HeatTolerance = MathF.Ceiling(Mix(g.HeatTolerance, seed.HeatTolerance, R()));
                    seed.IdealLight = MathF.Ceiling(Mix(g.IdealLight, seed.IdealLight, R()));
                    seed.LightTolerance = MathF.Ceiling(Mix(g.LightTolerance, seed.LightTolerance, R()));
                    seed.LowKpaTolerance = MathF.Ceiling(Mix(g.LowKpaTolerance, seed.LowKpaTolerance, R()));
                    seed.HighKpaTolerance = MathF.Ceiling(Mix(g.HighKpaTolerance, seed.HighKpaTolerance, R()));
                }

                break;

            case VgPlantGene.Ecophysiology:
                if (purge)
                {
                    seed.ToxinAffinity = g.ToxinAffinity;
                    seed.PestTolerance = g.PestTolerance;
                    seed.WeedTolerance = g.WeedTolerance;
                    seed.Lifespan = g.Lifespan;
                    seed.Endurance = g.Endurance;
                }
                else
                {
                    seed.ToxinAffinity = Round(Mix(g.ToxinAffinity, seed.ToxinAffinity, R()));
                    seed.PestTolerance = Round(Mix(g.PestTolerance, seed.PestTolerance, R()));
                    seed.WeedTolerance = Round(Mix(g.WeedTolerance, seed.WeedTolerance, R()));
                    seed.Lifespan = Round(Mix(g.Lifespan, seed.Lifespan, R()));
                    seed.Endurance = Round(Mix(g.Endurance, seed.Endurance, R()));
                }

                break;

            case VgPlantGene.Metabolism:
                if (purge)
                {
                    seed.NutrientConsumption = g.NutrientConsumption;
                    seed.FluidConsumption = g.FluidConsumption;
                    seed.Voracious = g.Voracious;
                    seed.Hematophage = g.Hematophage;
                }
                else
                {
                    seed.NutrientConsumption = Mix(g.NutrientConsumption, seed.NutrientConsumption, R());
                    seed.FluidConsumption = Mix(g.FluidConsumption, seed.FluidConsumption, R());
                    seed.Voracious = Math.Max(g.Voracious, seed.Voracious);
                    seed.Hematophage |= g.Hematophage;
                }

                break;

            case VgPlantGene.Development:
                if (purge)
                {
                    seed.Production = g.Production;
                    seed.Maturation = g.Maturation;
                    seed.Spread = g.Spread;
                    seed.HarvestRepeat = g.HarvestRepeat;
                    seed.Yield = g.Yield;
                }
                else
                {
                    seed.Production = Round(Mix(g.Production, seed.Production, R()));
                    seed.Maturation = Round(Mix(g.Maturation, seed.Maturation, R()));
                    seed.Spread = Math.Max(g.Spread, seed.Spread);
                    seed.HarvestRepeat = Math.Max(g.HarvestRepeat, seed.HarvestRepeat);
                    seed.Yield = Round(Mix(g.Yield, seed.Yield, R()));
                }

                break;

            case VgPlantGene.Xenophysiology:
                if (purge)
                {
                    seed.Teleporting = g.Teleporting;
                    seed.AlterTemp = g.AlterTemp;
                    seed.NoReact = g.NoReact;
                    seed.GasAbsorb = g.GasAbsorb;
                }
                else
                {
                    seed.Teleporting |= g.Teleporting;
                    seed.AlterTemp = MathF.Max(g.AlterTemp, seed.AlterTemp);
                    seed.NoReact |= g.NoReact;
                    seed.GasAbsorb |= g.GasAbsorb;
                }

                // vg13 exude_gasses |= the gene's (keys it doesn't have yet), cleared first on a purge.
                if (g.ExudeGasses.Count > 0)
                {
                    if (purge)
                        seed.ExudeGasses.Clear();
                    foreach (var (gas, amount) in g.ExudeGasses)
                        seed.ExudeGasses.TryAdd(gas, amount);
                }

                if (g.ConsumeGasses.Count > 0)
                {
                    if (purge)
                        seed.ConsumeGasses.Clear();
                    foreach (var (gas, amount) in g.ConsumeGasses)
                        seed.ConsumeGasses.TryAdd(gas, amount);
                }

                break;
        }
    }
}
