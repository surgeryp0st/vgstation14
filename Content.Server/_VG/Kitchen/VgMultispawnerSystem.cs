using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>vg13 multispawner spawn_children(): out of the microwave, it becomes its pieces.</summary>
public sealed class VgMultispawnerSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMultispawnerComponent, EntGotRemovedFromContainerMessage>((uid, comp, _) => TrySpawn((uid, comp)));
    }

    public void TrySpawn(EntityUid uid)
    {
        if (!TryComp<VgMultispawnerComponent>(uid, out var comp))
            return;
        TrySpawn((uid, comp));
    }

    public void TrySpawn(Entity<VgMultispawnerComponent> ent)
    {
        if (TerminatingOrDeleted(ent) || _container.IsEntityInContainer(ent))
            return;

        var coords = Transform(ent).Coordinates;
        _solutions.TryGetSolution(ent.Owner, VgGrownSystem.Solution, out var soln, out var solution);
        var total = solution?.Volume.Float() ?? 0;
        var count = Math.Max(1, (int) MathF.Ceiling(total / ent.Comp.ChildVolume));
        var share = FixedPoint2.New(total / count);
        for (var i = 0; i < count; i++)
        {
            var child = Spawn(ent.Comp.Child, coords);
            _transform.SetLocalPosition(child, Transform(child).LocalPosition + new System.Numerics.Vector2(_random.NextFloat(-0.25f, 0.25f), _random.NextFloat(-0.25f, 0.25f)));
            if (soln == null || !_solutions.TryGetSolution(child, VgGrownSystem.Solution, out var childSoln, out _))
                continue;
            // vg13 trans_to(): the share goes on top of the piece's own reagents.
            var split = _solutions.SplitSolution(soln.Value, share);
            _solutions.TryAddSolution(childSoln.Value, split);
        }

        QueueDel(ent);
    }
}
