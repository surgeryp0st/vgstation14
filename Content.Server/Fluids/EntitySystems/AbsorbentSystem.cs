using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Timing;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.Map;

namespace Content.Server.Fluids.EntitySystems;

/// <inheritdoc/>
public sealed partial class AbsorbentSystem : SharedAbsorbentSystem
{
    [Dependency] private UseDelaySystem _useDelay = default!;

    /// <summary>
    /// /vg/: spill 20% of the mop contents (down to 1u, then whatever is left) onto the floor.
    /// </summary>
    protected override void SpillMop(Entity<AbsorbentComponent> ent, EntityUid user, EntityCoordinates clickLocation)
    {
        if (!SolutionContainer.TryGetSolution(ent.Owner, ent.Comp.SolutionName, out var absorberSoln))
            return;

        if (TryComp<UseDelayComponent>(ent, out var useDelay) && _useDelay.IsDelayed((ent, useDelay)))
            return;

        var solution = absorberSoln.Value.Comp.Solution;
        var spillAmount = solution.Volume > 5
            ? solution.Volume * 0.2
            : solution.Volume > 1
                ? 1
                : solution.Volume;

        if (spillAmount == FixedPoint2.Zero)
            return;

        var spill = SolutionContainer.SplitSolution(absorberSoln.Value, spillAmount);

        // Failed to create a puddle: put the solution back in the absorber.
        if (!Puddle.TrySpillAt(clickLocation, spill, out _))
            SolutionContainer.TryAddSolution(absorberSoln.Value, spill);
    }
}
