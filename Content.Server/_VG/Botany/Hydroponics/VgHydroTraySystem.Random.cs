using System.Linq;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared.Atmos;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

public sealed partial class VgHydroTraySystem
{
    private static readonly Gas[] RandomGases = { Gas.Oxygen, Gas.Nitrogen, Gas.Plasma, Gas.CarbonDioxide };

    /// <summary>
    ///     vg13 SSplant.create_random_seed(): a new line of strange plants (seed.randomize()), registered with a
    ///     variety number. Made to survive on the station, it keeps the default climate needs and eats no plasma or CO2.
    /// </summary>
    public VgSeedData CreateRandomSeed(bool surviveOnStation)
    {
        var seed = new VgSeedData();
        Randomize(seed);
        seed.Uid = 0;
        RegisterLine(seed);

        if (!surviveOnStation)
            return seed;

        seed.ConsumeGasses.Remove(Gas.Plasma);
        seed.ConsumeGasses.Remove(Gas.CarbonDioxide);
        seed.Chems.RemoveAll(c => c.Reagent == "phenol");
        var defaults = new VgSeedData();
        seed.IdealHeat = defaults.IdealHeat;
        seed.HeatTolerance = defaults.HeatTolerance;
        seed.IdealLight = defaults.IdealLight;
        seed.LightTolerance = defaults.LightTolerance;
        seed.LowKpaTolerance = defaults.LowKpaTolerance;
        seed.HighKpaTolerance = defaults.HighKpaTolerance;
        return seed;
    }

    /// <summary>vg13 seed.randomize().</summary>
    private void Randomize(VgSeedData seed)
    {
        seed.Roundstart = false;
        seed.SeedName = "strange plant";
        seed.DisplayName = "strange plants";
        seed.Mysterious = true;
        seed.SeedNoun = _random.Pick(new[] { "spores", "nodes", "cuttings", "seeds" });

        _produceTypes ??= _proto.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.ID.StartsWith("VgProduce") && p.Components.ContainsKey("VgGrown"))
            .Select(p => new EntProtoId(p.ID)).ToList();
        seed.Products = _produceTypes.Count > 0 ? new() { _random.Pick(_produceTypes) } : new();
        seed.Potency = _random.Next(5, 31);
        RandomizeIcon(seed);

        if (_random.Prob(0.4f))
            seed.HarvestRepeat = 1;

        if (_random.Prob(0.05f))
        {
            seed.ConsumeGasses = new() { [_random.Pick(RandomGases)] = _random.Next(3, 10) };
            if (_random.Prob(0.1f))
                seed.GasAbsorb = true;
        }

        if (_random.Prob(0.05f))
            seed.ExudeGasses = new() { [_random.Pick(RandomGases)] = _random.Next(3, 10) };

        seed.Chems = new();
        if (_random.Prob(0.8f))
            seed.Chems.Add(new VgSeedChem { Reagent = "Nutriment", Amount = _random.Next(1, 6), Divisor = _random.Next(5, 11) });
        var additional = _random.Next(0, 6);
        for (var i = 0; i < additional; i++)
        {
            if (!AddRandomChemical(seed))
                break;
        }

        seed.NutrientConsumption = _random.Next(0, 29) / 10f;
        seed.FluidConsumption = _random.Next(0, 10);
        seed.IdealHeat = _random.Next(273, 314);
        seed.HeatTolerance = _random.Next(10, 31);
        seed.IdealLight = _random.Next(2, 11);
        seed.LightTolerance = _random.Next(2, 8);
        seed.ToxinAffinity = _random.Next(1, 11);
        seed.PestTolerance = _random.Next(20, 71);
        seed.WeedTolerance = _random.Next(20, 71);
        seed.LowKpaTolerance = _random.Next(10, 51);
        seed.HighKpaTolerance = _random.Next(100, 301);

        if (_random.Prob(0.05f))
            seed.AlterTemp = 1;
        if (_random.Prob(0.05f))
            seed.Voracious = 2;
        else if (_random.Prob(0.05f))
            seed.Voracious = 1;
        if (_random.Prob(0.05f))
            seed.Spread = 2;
        else if (_random.Prob(0.05f))
            seed.Spread = 1;
        if (_random.Prob(0.1f))
        {
            seed.Biolum = true;
            seed.BiolumColour = RandomColour(0, 255);
        }

        if (_random.Prob(0.05f))
            seed.Hematophage = true;
        if (_random.Prob(0.05f))
            seed.Thorny = true;
        if (_random.Prob(0.05f))
            seed.Stinging = true;
        if (_random.Prob(0.05f))
            seed.Ligneous = true;
        if (_random.Prob(0.05f))
            seed.Juicy = 2;
        else if (_random.Prob(0.05f))
            seed.Juicy = 1;
        if (_random.Prob(0.05f))
            seed.NoReact = true;

        seed.Endurance = _random.Next(60, 101);
        seed.Yield = _random.Next(2, 16);
        seed.Maturation = _random.Next(3, 16);
        seed.Production = _random.Next(3, 11);
        seed.Lifespan = _random.Next(4, 16) * 5;
    }
}
