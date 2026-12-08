using System.Linq;
using Content.Shared.Nutrition;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 snack consume(): eating infected food means a 100% chance of infection.
/// </summary>
public sealed class VgInfectedFoodSystem : EntitySystem
{
    [Dependency] private VgDiseaseSystem _disease = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPathogenContaminatedComponent, IngestedEvent>(OnIngested);
    }

    private void OnIngested(Entity<VgPathogenContaminatedComponent> ent, ref IngestedEvent args)
    {
        foreach (var disease in _disease.Contamination(ent).Values.ToList())
        {
            _disease.Infect(args.Target, disease, true, $"(Ate an infected {Name(ent)})");
        }
    }
}
