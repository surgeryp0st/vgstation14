using Content.Shared.FixedPoint;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 snacks: a bite is the food's bitesize when that's worked out at runtime (<see cref="VgFoodComponent.BiteSize"/>).
/// </summary>
public sealed class VgFoodSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFoodComponent, BeforeIngestedEvent>(OnBeforeIngested, after: [typeof(IngestionSystem)]);
    }

    private void OnBeforeIngested(Entity<VgFoodComponent> ent, ref BeforeIngestedEvent args)
    {
        if (args.Cancelled || ent.Comp.BiteSize is not { } bite || args.Solution is not { } solution)
            return;

        args.Transfer = FixedPoint2.Min(FixedPoint2.New(bite), solution.Volume);
    }

    public void SetBiteSize(Entity<VgFoodComponent?> ent, float? bite)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;
        ent.Comp.BiteSize = bite;
        Dirty(ent);
    }
}
