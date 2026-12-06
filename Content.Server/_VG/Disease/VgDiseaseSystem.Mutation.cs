using Robust.Shared.Random;
using Content.Shared._VG.Disease;

namespace Content.Server._VG.Disease;

/// <summary>
///     Where a pathogen incubates: the reagents it feeds on (a body's chemicals, a dish's growth medium) and which
///     effect, if any, an incubator focuses mutations on.
/// </summary>
public interface IVgIncubator
{
    bool Has(string reagent, float amount);

    /// <summary>
    ///     Removes up to <paramref name="amount"/>; whether there was any to remove.
    /// </summary>
    bool Remove(string reagent, float amount);

    /// <summary>
    ///     The stage whose effect mutations are focused on, or 0.
    /// </summary>
    int FocusStage => 0;
}

/// <summary>
///     What an incubation changed, for the incubator to show.
/// </summary>
public struct VgIncubationResult
{
    public float StrengthChange;
    public float RobustnessChange;
    public float EffectStrengthChange;

    /// <summary>
    ///     An effect or antigen mutated: the strain is a new one now.
    /// </summary>
    public bool Major;
}

public sealed partial class VgDiseaseSystem
{
    public const string Mutagen = "UnstableMutagen";
    public const string Creatine = "creatine";
    public const string Spaceacillin = "spaceacillin";
    public const string Radium = "Radium";

    /// <summary>
    ///     A body as an incubator: its bloodstream chemicals.
    /// </summary>
    private sealed class BodyIncubator(VgDiseaseSystem system, EntityUid body) : IVgIncubator
    {
        public bool Has(string reagent, float amount)
        {
            return system.ChemicalAmount(body, reagent) >= amount;
        }

        public bool Remove(string reagent, float amount)
        {
            return system.RemoveChemical(body, reagent, amount);
        }
    }

    /// <summary>
    ///     vg13 incubate(): how a pathogen mutates in an incubator (or, less often, an irradiated body), by what it's fed.
    ///     Mutagen and creatine: more robust, stronger effects. Mutagen and spaceacillin: the reverse. Mutagen alone: a
    ///     new effect. Creatine alone: stronger. Spaceacillin alone: weaker. Radium: a new antigen.
    /// </summary>
    public VgIncubationResult Incubate(VgDisease d, IVgIncubator incubator, float mutateChance = 1, bool inBody = false)
    {
        var result = new VgIncubationResult();
        mutateChance *= d.MutationModifier;
        if (mutateChance <= 0)
            return result;

        var focus = Math.Clamp(incubator.FocusStage, 0, d.MaxStage);
        var chance = Math.Clamp(mutateChance / 100f, 0, 1);

        if (incubator.Has(Mutagen, 0.5f) && incubator.Has(Creatine, 0.5f))
        {
            incubator.Remove(Mutagen, 0.5f);
            incubator.Remove(Creatine, 0.5f);
            d.Log.Add("Robustness Strengthening (Mutagen and Creatine)");
            var change = _random.Next(1, 6);
            d.Robustness = Math.Min(100, d.Robustness + change);
            foreach (var e in d.Effects)
            {
                // vg13's focus check (!e.stage == focus) never skips anything; kept as it plays.
                e.TweakMultiplier(0.1f);
                MinorMutate(d);
            }

            result.RobustnessChange = change;
            result.EffectStrengthChange = 0.1f;
        }
        else if (incubator.Has(Mutagen, 0.5f) && incubator.Has(Spaceacillin, 0.5f))
        {
            incubator.Remove(Mutagen, 0.5f);
            incubator.Remove(Spaceacillin, 0.5f);
            d.Log.Add("Robustness Weakening (Mutagen and Spaceacillin)");
            var change = _random.Next(1, 6);
            d.Robustness = Math.Max(0, d.Robustness - change);
            foreach (var e in d.Effects)
            {
                e.TweakMultiplier(-0.1f);
                MinorMutate(d);
            }

            result.RobustnessChange = -change;
            result.EffectStrengthChange = -0.1f;
        }
        else
        {
            if (incubator.Remove(Mutagen, 0.05f) && _random.Prob(chance))
            {
                d.Log.Add("Effect Mutation (Mutagen)");
                EffectMutate(d, inBody, focus);
                result.Major = true;
            }

            if (incubator.Remove(Creatine, 0.05f) && _random.Prob(chance))
            {
                d.Log.Add("Strengthening (Creatine)");
                var change = _random.Next(1, 6);
                d.Strength = Math.Min(100, d.Strength + change);
                result.StrengthChange += change;
            }

            if (incubator.Remove(Spaceacillin, 0.05f) && _random.Prob(chance))
            {
                d.Log.Add("Weakening (Spaceacillin)");
                var change = _random.Next(1, 6);
                d.Strength = Math.Max(0, d.Strength - change);
                result.StrengthChange -= change;
            }
        }

        if (incubator.Remove(Radium, 0.02f) && _random.Prob(chance / 8))
        {
            d.Log.Add("Antigen Mutation (Radium)");
            AntigenMutate(d);
            result.Major = true;
        }

        return result;
    }

    /// <summary>
    ///     vg13 effectmutate(): a new strain ID, a shifted dish colour, and one effect swapped for another of the same
    ///     stage and a nearby danger (in a body, never more than one level worse).
    /// </summary>
    public void EffectMutate(VgDisease d, bool inBody = false, int specificStage = 0)
    {
        if (d.Effects.Count == 0)
            return;

        d.SubId = _random.Next(0, 10000);
        d.Color = Color.InterpolateBetween(d.Color, RandomDishColor("789abcde"), 0.25f);
        var i = specificStage > 0 ? Math.Min(specificStage, d.Effects.Count) - 1 : _random.Next(d.Effects.Count);
        var old = d.Effects[i];
        var bad = (int) old.Badness;
        var replacement = inBody
            ? NewRandomEffect(Math.Min(5, bad + 1), Math.Max(0, bad - 1), old.Stage, old.GetType())
            : NewRandomEffect(Math.Min(5, bad + 2), Math.Max(0, bad - 3), old.Stage, old.GetType());
        d.Effects[i] = replacement;
        d.Log.Add($"Mutated effect {old.Id} {old.Chance}% into {replacement.Id} {replacement.Chance}%.");
    }

    /// <summary>
    ///     vg13 antigenmutate(): a new strain ID and new antigens, mostly blood and common ones.
    /// </summary>
    public void AntigenMutate(VgDisease d)
    {
        d.SubId = _random.Next(0, 10000);
        var old = d.AntigenString();
        RollAntigens(d, new Dictionary<VgAntigenFamily, float>
        {
            [VgAntigenFamily.Blood] = 2,
            [VgAntigenFamily.Common] = 2,
            [VgAntigenFamily.Rare] = 1,
        });
        d.Log.Add($"Mutated antigen {old} into {d.AntigenString()}.");
    }

    /// <summary>
    ///     vg13 minormutate(): a random effect may reroll its chance, and the infection chance moves within 10 of base.
    /// </summary>
    public void MinorMutate(VgDisease d)
    {
        if (d.Effects.Count > 0)
            _random.Pick(d.Effects).MinorMutate(_random);
        d.InfectionChance = Math.Clamp(d.InfectionChanceBase + _random.Next(-10, 11), 0, 100);
    }
}
