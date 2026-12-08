using Content.Shared._VG.Chemistry;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Nutrition;

/// <summary>
///     vg13 eating and drinking: the food's reagents go straight into the mob's body (its bloodstream's chemicals)
///     instead of SS14's stomach, and the Life() tick metabolises them from there.
/// </summary>
public sealed partial class VgIngestionSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private const float T0C = 273.15f;

    /// <summary>
    ///     vg13 STEAMTEMP.
    /// </summary>
    private const float SteamTemp = T0C + 50;

    /// <summary>
    ///     A vg13 body eats what a human stomach does: anything but food that needs a special stomach.
    /// </summary>
    public bool IsDigestible(EntityUid food)
    {
        var ev = new IsDigestibleEvent();
        RaiseLocalEvent(food, ref ev);
        return ev.Digestible && (ev.Universal || !ev.SpecialDigestion);
    }

    /// <summary>
    ///     How much more the body can take in.
    /// </summary>
    public FixedPoint2 AvailableVolume(EntityUid target)
    {
        if (!TryComp<BloodstreamComponent>(target, out var bloodstream)
            || !_solutions.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var solution))
            return FixedPoint2.Zero;

        return solution.AvailableVolume;
    }

    /// <summary>
    ///     vg13 <c>reagents.get_reagent_amount()</c> on the mob.
    /// </summary>
    public float ReagentAmount(EntityUid target, string reagent)
    {
        if (!TryComp<BloodstreamComponent>(target, out var bloodstream)
            || !_solutions.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var solution))
            return 0;

        return solution.GetTotalPrototypeQuantity(reagent).Float();
    }

    /// <summary>
    ///     Puts <paramref name="solution"/> in the body; false when it doesn't all fit ("you cannot eat any more").
    /// </summary>
    public bool TryIngest(EntityUid target, Solution solution)
    {
        var consumed = ConsumedTemperature(solution.Temperature);
        var before = new Dictionary<string, float>();
        if (TryComp<VgMetabolismComponent>(target, out var metabolism) && TryComp<BloodstreamComponent>(target, out var bloodstream) &&
            _solutions.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var body))
        {
            foreach (var quantity in solution.Contents)
            {
                before[quantity.Reagent.Prototype] = body.GetTotalPrototypeQuantity(quantity.Reagent.Prototype).Float();
            }
        }

        if (!_bloodstream.TryAddToBloodstream(target, solution))
            return false;

        if (metabolism == null)
            return true;

        // vg13 add_reagent(): adj_temp = (adj_temp * volume + temp_adj * amount) / (volume + amount).
        foreach (var quantity in solution.Contents)
        {
            var id = quantity.Reagent.Prototype;
            if (_proto.TryIndex<VgReagentPrototype>(id, out var vg) && vg.AdjTemp != 0)
                continue;

            var volume = before.GetValueOrDefault(id);
            var amount = quantity.Quantity.Float();
            var old = metabolism.ConsumedTemperature.GetValueOrDefault(id);
            var adj = (old * volume + consumed * amount) / (volume + amount);
            if (adj == 0)
                metabolism.ConsumedTemperature.Remove(id);
            else
                metabolism.ConsumedTemperature[id] = adj;
        }

        return true;
    }

    /// <summary>
    ///     vg13 adjust_consumed_reagents_temp(): food or drink below freezing cools by 3, just above it by 1.5; above
    ///     30 C it warms by a kelvin per degree, up to 20 at steam temperature.
    /// </summary>
    public static float ConsumedTemperature(float temperature)
    {
        if (temperature <= T0C)
            return -3;
        if (temperature <= T0C + 10)
            return -1.5f;
        if (temperature >= SteamTemp)
            return 20;
        if (temperature >= T0C + 30)
            return MathF.Min(temperature - (T0C + 30), 20);
        return 0;
    }
}
