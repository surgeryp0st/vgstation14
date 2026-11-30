using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;

namespace Content.Shared._VG.Nutrition;

/// <summary>
///     vg13 eating and drinking: the food's reagents go straight into the mob's body (its bloodstream)
///     instead of SS14's stomach, and the Life() tick metabolises them from there.
/// </summary>
/// <remarks>
///     Upstream SS14 merged the bloodstream's separate chemical solution into the blood solution, so the reagents
///     now land there. TODO VG: decide whether vg13 bodies get their own reagent holder again (vg13 keeps
///     mob reagents and blood apart).
/// </remarks>
public sealed class VgIngestionSystem : EntitySystem
{
    [Dependency] private readonly BloodstreamSystem _bloodstream = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;

    public bool Applies(EntityUid target)
    {
        return HasComp<VgNutritionComponent>(target);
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
    ///     Puts <paramref name="solution"/> in the body; false when it doesn't all fit ("you cannot eat any more").
    /// </summary>
    public bool TryIngest(EntityUid target, Solution solution)
    {
        return _bloodstream.TryAddToBloodstream(target, solution);
    }
}
