using System.Linq;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared.Atmos;
using Content.Shared.Random;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>vg13 PLANT_* mutation types a caller can ask for.</summary>
public enum VgMutation : byte
{
    Potency,
    Chemical,
}

public sealed partial class VgHydroTraySystem
{
    /// <summary>vg13 add_random_chemical()'s weighted pool.</summary>
    private static readonly ProtoId<WeightedRandomPrototype> RandomChemicals = "VgPlantRandomChemicals";

    private List<EntProtoId>? _produceTypes;

    private void Message(Entity<VgHydroTrayComponent> ent, string key, params (string, object)[] args)
    {
        var all = new (string, object)[args.Length + 1];
        all[0] = ("plant", ent.Comp.Seed?.DisplayName ?? string.Empty);
        args.CopyTo(all, 1);
        _vgPopup.Visible(ent, VgChatFormat.Wrap(key, all), null, null);
    }

    /// <summary>vg13 log-scaled stat increase with diminishing returns toward a hard cap.</summary>
    private static float Raise(float value, float hardcap, float maxChange)
    {
        if (value <= 0)
            return MathF.Round(maxChange * hardcap * 10) / 10;
        var step = hardcap - hardcap / 2 * MathF.Round(MathF.Log10(value / hardcap * 100), 2);
        return MathF.Round(MathF.Min(step, maxChange * hardcap) * 10) / 10;
    }

    /// <summary>vg13's matching decrease for stats where lower is better.</summary>
    private static float Lower(float value, float hardcap, float maxChange)
    {
        if (value <= 0)
            return 0;
        var step = hardcap - hardcap / 2 * MathF.Round(MathF.Log10(hardcap / value * 100), 2);
        return MathF.Round(MathF.Min(step, maxChange * value) * 10) / 10;
    }

    /// <summary>
    ///     vg13 mutate(): a random change in a gene group (or the one asked for). A young plant with mutant varieties
    ///     turns into one of them instead.
    /// </summary>
    public void Mutate(Entity<VgHydroTrayComponent> ent, VgPlantGene? gene = null, VgMutation? specific = null)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } old || old.Immutable != 0)
            return;

        if (tray.Age < 3 && old.Mutants.Count > 0 && gene != null)
        {
            MutateSpecies(ent);
            return;
        }

        gene ??= (VgPlantGene) _random.Next(8);
        CheckForDivergence(ent);
        var seed = tray.Seed!;

        switch (gene)
        {
            case VgPlantGene.Phytochemistry:
                if (specific == VgMutation.Chemical || (specific == null && _random.Prob(0.15f)))
                {
                    if (seed.Chems.Count == 0)
                    {
                        Message(ent, "vg-plant-mutate-empty-gland");
                        break;
                    }

                    if (_random.Prob(0.5f) && seed.Chems.Count > 1 && RemoveRandomChemical(seed))
                        Message(ent, "vg-plant-mutate-gland-withers");
                    if (_random.Prob(0.5f) && AddRandomChemical(seed))
                        Message(ent, "vg-plant-mutate-gland-grows");
                    break;
                }

                if (seed.Potency <= 0)
                    return;
                seed.Potency += Raise(seed.Potency, 200.15f, 0.11f);
                Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-quivers")));
                break;

            case VgPlantGene.Morphology:
                switch (_random.Next(6))
                {
                    case 0:
                        _produceTypes ??= _proto.EnumeratePrototypes<EntityPrototype>()
                            .Where(p => !p.Abstract && p.ID.StartsWith("VgProduce") && p.Components.ContainsKey("VgGrown"))
                            .Select(p => new EntProtoId(p.ID)).ToList();
                        if (_produceTypes.Count > 0)
                            seed.Products.Add(_random.Pick(_produceTypes));
                        Message(ent, "vg-plant-mutate-products");
                        break;
                    case 1:
                        seed.Thorny = !seed.Thorny;
                        Message(ent, seed.Thorny ? "vg-plant-mutate-thorny" : "vg-plant-mutate-unthorny");
                        break;
                    case 2:
                        seed.Juicy = (seed.Juicy + 1) % 3;
                        Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-wobbles")));
                        break;
                    case 3:
                        seed.Ligneous = !seed.Ligneous;
                        Message(ent, seed.Ligneous ? "vg-plant-mutate-ligneous" : "vg-plant-mutate-unligneous");
                        break;
                    case 4:
                        seed.Stinging = !seed.Stinging;
                        Message(ent, seed.Stinging ? "vg-plant-mutate-stinging" : "vg-plant-mutate-unstinging");
                        break;
                    default:
                        RandomizeIcon(seed);
                        Message(ent, "vg-plant-mutate-appearance");
                        break;
                }

                break;

            case VgPlantGene.Bioluminescence:
            {
                // pick(biolum ? 10 : 0; colour, biolum ? 1 : 10; toggle)
                var colourWeight = seed.Biolum ? 10 : 0;
                var toggleWeight = seed.Biolum ? 1 : 10;
                if (_random.Next(colourWeight + toggleWeight) < colourWeight)
                {
                    seed.BiolumColour = RandomColour(75, 190);
                    Message(ent, "vg-plant-mutate-glow-colour", ("colour", seed.BiolumColour.Value.ToHex()));
                }
                else
                {
                    seed.Biolum = !seed.Biolum;
                    if (seed.Biolum)
                    {
                        seed.BiolumColour ??= RandomColour(0, 255);
                        Message(ent, "vg-plant-mutate-glow");
                    }
                    else
                        Message(ent, "vg-plant-mutate-unglow");
                }

                CheckLight(ent);
                break;
            }

            case VgPlantGene.Ecology:
                switch (_random.Next(5))
                {
                    case 0:
                        seed.IdealHeat = _random.Next(253, 344);
                        break;
                    case 1:
                        seed.HeatTolerance += Raise(seed.HeatTolerance, 800, 0.10f);
                        break;
                    case 2:
                        seed.LowKpaTolerance = seed.LowKpaTolerance < 1 ? 0 : seed.LowKpaTolerance - Lower(seed.LowKpaTolerance, 0.1f, 0.15f);
                        seed.HighKpaTolerance += Raise(seed.HighKpaTolerance, 500, 0.15f);
                        break;
                    case 3:
                        seed.LightTolerance += Raise(seed.LightTolerance, 10, 0.15f);
                        break;
                    default:
                        seed.IdealLight = _random.Next(2, 11);
                        break;
                }

                Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-shakes")));
                break;

            case VgPlantGene.Ecophysiology:
                switch (_random.Next(5))
                {
                    case 0:
                        seed.ToxinAffinity += Raise(seed.ToxinAffinity, 110, 0.15f);
                        break;
                    case 1:
                        seed.WeedTolerance += Raise(seed.WeedTolerance, 110, 0.15f);
                        break;
                    case 2:
                        seed.PestTolerance += Raise(seed.PestTolerance, 110, 0.15f);
                        break;
                    case 3:
                        seed.Lifespan += Raise(seed.Lifespan, 125, 0.15f);
                        break;
                    default:
                        seed.Endurance += Raise(seed.Endurance, 125, 0.15f);
                        break;
                }

                Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-quivers")));
                break;

            case VgPlantGene.Metabolism:
            {
                // pick(30 nutrient, 30 fluid, 20 voracious, 20 hematophage)
                var roll = _random.Next(100);
                if (roll < 30)
                {
                    seed.NutrientConsumption = seed.NutrientConsumption < 0.1f ? 0 : seed.NutrientConsumption * 0.84f;
                    Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-rustles")));
                }
                else if (roll < 60)
                {
                    seed.FluidConsumption = seed.FluidConsumption < 0.1f ? 0 : seed.FluidConsumption * 0.84f;
                    Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-rustles")));
                }
                else if (roll < 80)
                {
                    seed.Voracious = (seed.Voracious + 1) % 3;
                    Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-hungry")));
                }
                else
                {
                    seed.Hematophage = !seed.Hematophage;
                    if (seed.Hematophage)
                    {
                        Message(ent, "vg-plant-mutate-hematophage");
                        AddNutrient(ent, -80);
                    }
                    else
                        Message(ent, "vg-plant-mutate-unhematophage");
                }

                break;
            }

            case VgPlantGene.Development:
            {
                int kind;
                if (MathHelper.CloseTo(seed.Yield, -1))
                    kind = _random.Next(3); // production, maturation, spread
                else
                {
                    // pick(28 production, 28 maturation, 8 spread, 8 harvest, 28 yield)
                    var roll = _random.Next(100);
                    kind = roll < 28 ? 0 : roll < 56 ? 1 : roll < 64 ? 2 : roll < 72 ? 3 : 4;
                }

                switch (kind)
                {
                    case 0:
                        seed.Production -= Lower(seed.Production, 1, 0.15f);
                        Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-wriggles")));
                        break;
                    case 1:
                        seed.Maturation -= Lower(seed.Maturation, 1.1f, 0.15f);
                        Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-wriggles")));
                        break;
                    case 2:
                        seed.Spread = (seed.Spread + 1) % 3;
                        Message(ent, seed.Spread switch
                        {
                            1 => "vg-plant-mutate-spread-creeper",
                            2 => "vg-plant-mutate-spread-vine",
                            _ => "vg-plant-mutate-spread-none",
                        });
                        break;
                    case 3:
                    {
                        var repeat = seed.HarvestRepeat == 2 ? 1 : seed.HarvestRepeat == 0 ? 1 : 0;
                        Message(ent, seed.HarvestRepeat < repeat ? "vg-plant-mutate-harvest-repeat" : "vg-plant-mutate-harvest-once");
                        seed.HarvestRepeat = repeat;
                        break;
                    }
                    default:
                        if (seed.Yield <= 0)
                            return;
                        seed.Yield += Raise(seed.Yield, 16, 0.15f);
                        break;
                }

                break;
            }

            case VgPlantGene.Xenophysiology:
                switch (_random.Next(4))
                {
                    case 0:
                        seed.Teleporting = !seed.Teleporting;
                        Message(ent, seed.Teleporting ? "vg-plant-mutate-teleporting" : "vg-plant-mutate-unteleporting");
                        break;
                    case 1:
                    {
                        Gas[] gases = [Gas.Oxygen, Gas.Nitrogen, Gas.Plasma, Gas.CarbonDioxide];
                        if (seed.ConsumeGasses.Count > 0 && _random.Prob(0.5f))
                            seed.ConsumeGasses.Remove(_random.Pick(seed.ConsumeGasses.Keys.ToList()));
                        if (_random.Prob(0.5f))
                            seed.ConsumeGasses[_random.Pick(gases)] = _random.Next(3, 10);
                        if (seed.ExudeGasses.Count > 0 && _random.Prob(0.5f))
                            seed.ExudeGasses.Remove(_random.Pick(seed.ExudeGasses.Keys.ToList()));
                        if (_random.Prob(0.5f))
                            seed.ExudeGasses[_random.Pick(gases)] = _random.Next(3, 10);
                        Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-rustles")));
                        break;
                    }
                    case 2:
                        seed.AlterTemp = seed.AlterTemp != 0 ? 0 : 1;
                        Message(ent, "vg-plant-mutate-generic", ("text", Loc.GetString("vg-plant-mutate-rustles")));
                        break;
                    default:
                        // PLANT_NOREACT is in vg13's pick list but has no case: nothing happens.
                        break;
                }

                break;
        }

        UpdateAppearance(ent);
    }

    /// <summary>vg13 mutate_species(): the plant becomes one of its line's mutant varieties.</summary>
    public void MutateSpecies(Entity<VgHydroTrayComponent> ent)
    {
        var tray = ent.Comp;
        if (tray.Seed is not { } old || old.Mutants.Count == 0 || old.Immutable > 0)
            return;

        var pick = _random.Pick(old.Mutants);
        if (!_proto.TryIndex<VgSeedPrototype>(pick, out var proto))
            return;

        var previous = old.DisplayName;
        var plural = old.Plural;
        tray.Seed = proto.Seed.Clone();
        tray.SeedProto = pick;
        tray.Dead = false;
        tray.Age = 1;
        tray.NextCycle = _timing.CurTime + tray.CycleDelay;
        tray.Harvest = 0;
        tray.Sampled = false;
        _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-plant-mutate-species", ("previous", previous), ("plural", plural ? "have" : "has"), ("plant", proto.Seed.DisplayName)), null, null);
        CheckLight(ent);
        UpdateAppearance(ent);
    }

    /// <summary>vg13 add_random_chemical(): a weighted pick of the chemicals it doesn't make yet, rand(1,5) + potency/rand(10,15).</summary>
    public bool AddRandomChemical(VgSeedData seed)
    {
        if (!_proto.TryIndex(RandomChemicals, out var pool))
            return false;

        var weights = new Dictionary<string, float>(pool.Weights);
        foreach (var chem in seed.Chems)
            weights.Remove(chem.Reagent);
        if (weights.Count == 0)
            return false;

        var roll = _random.NextFloat() * weights.Values.Sum();
        var pick = weights.Keys.Last();
        foreach (var (id, weight) in weights)
        {
            roll -= weight;
            if (roll > 0)
                continue;
            pick = id;
            break;
        }

        seed.Chems.Add(new VgSeedChem { Reagent = pick, Amount = _random.Next(1, 6), Divisor = _random.Next(10, 16) });
        return true;
    }

    public bool RemoveRandomChemical(VgSeedData seed)
    {
        if (seed.Chems.Count == 0)
            return false;
        seed.Chems.RemoveAt(_random.Next(seed.Chems.Count));
        return true;
    }

    /// <summary>vg13 randomize_icon(): another roundstart plant's look.</summary>
    private void RandomizeIcon(VgSeedData seed)
    {
        var all = _proto.EnumeratePrototypes<VgSeedPrototype>().ToList();
        if (all.Count == 0)
            return;
        var other = _random.Pick(all).Seed;
        seed.PlantRsi = other.PlantRsi;
        seed.ProduceState = "produce";
        seed.GrowthStages = other.GrowthStages;
    }

    /// <summary>vg13 get_random_colour(simple, lower, upper).</summary>
    private Color RandomColour(int lower, int upper)
    {
        // vg13 rgb() takes 0-255; Color's float constructor takes 0-1 (ints bind to it and glow blinding white).
        return new Color((byte) _random.Next(lower, upper + 1), (byte) _random.Next(lower, upper + 1), (byte) _random.Next(lower, upper + 1));
    }
}
