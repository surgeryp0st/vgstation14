using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Examine;

namespace Content.Shared.Chemistry.EntitySystems;

public abstract partial class SharedSolutionContainerSystem
{
    /// <summary>
    ///     vg13 /datum/reagents get_examine(): every reagent by name and amount ("It contains:", "30 units of Robust
    ///     Harvest"), in place of SS14's colour description that names only "recognizable" reagents.
    /// </summary>
    /// <returns>True: SS14's own examine text is skipped (kept in the upstream file for merges).</returns>
    private bool VgExamineSolution(Entity<ExaminableSolutionComponent> entity, Solution solution, ExaminedEvent args)
    {
        using (args.PushGroup(nameof(ExaminableSolutionComponent)))
        {
            if (solution.Contents.Count == 0)
            {
                args.PushMarkup(Loc.GetString("vg-solution-examine-nothing"));
                return true;
            }

            args.PushMarkup(Loc.GetString("vg-solution-examine-contains"));
            foreach (var reagent in solution.Contents)
            {
                var name = ProtoMan.TryIndex<ReagentPrototype>(reagent.Reagent.Prototype, out var proto)
                    ? proto.LocalizedName
                    : reagent.Reagent.Prototype.ToString();
                args.PushMarkup(Loc.GetString("vg-solution-examine-reagent",
                    ("amount", reagent.Quantity), ("name", name)));
            }
        }
        return true;
    }
}
