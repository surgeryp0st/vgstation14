using Content.Shared._VG.Botany.Hydroponics;
using Robust.Server.GameObjects;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>vg13 clover shift_leaves() and update_leaves() (code/modules/hydroponics/grown.dm). vg13's luck isn't ported.</summary>
public sealed class VgCloverSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private VgGrownSystem _grown = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCloverComponent, MapInitEvent>(OnMapInit, after: new[] { typeof(VgGrownSystem) });
        SubscribeLocalEvent<VgCloverComponent, VgProductSpawnedEvent>(OnProductSpawned);
    }

    /// <summary>A clover spawned on its own (a map, a crate): the prototype line's potency.</summary>
    private void OnMapInit(Entity<VgCloverComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Leaves < 0)
        {
            var potency = TryComp(ent, out VgGrownComponent? grown) ? _grown.GetSeed(grown)?.Potency ?? 0 : 0;
            ent.Comp.Leaves = ShiftLeaves(potency);
        }
        Update(ent);
    }

    /// <summary>A harvested clover: rolled again with the harvested line's potency, as vg13's initialize(harvester).</summary>
    private void OnProductSpawned(Entity<VgCloverComponent> ent, ref VgProductSpawnedEvent args)
    {
        ent.Comp.Leaves = ShiftLeaves(args.Seed.Potency);
        Update(ent);
    }

    /// <summary>vg13 shift_leaves(mut).</summary>
    private int ShiftLeaves(float mut)
    {
        var leaves = 3;
        if (!_random.Prob(Math.Clamp(mut / 3f, 0f, 66f) / 100f))
            return leaves;

        var shift = 1;
        var prob2 = MathF.Max(Math.Clamp(mut, 0f, 21f) / 21f, 0.1f);
        for (var i = 0; i < 7; i++)
        {
            // vg13 prob() takes a percentage: prob(prob2) with prob2 at most 1 is a 1% chance at most.
            if (_random.Prob(prob2 / 100f))
                shift++;
        }
        leaves += shift * _random.Pick(new[] { -1, 1 });
        if (_random.Prob(0.03f))
            leaves = Math.Clamp(leaves, 0, 7);
        else if (leaves is < 0 or > 7)
            leaves = 3;
        return leaves;
    }

    /// <summary>vg13 update_leaves().</summary>
    private void Update(Entity<VgCloverComponent> ent)
    {
        var leaves = Math.Clamp(ent.Comp.Leaves, 0, 7);
        _meta.SetEntityName(ent, Loc.GetString($"vg-clover-name-{leaves}"));
        _meta.SetEntityDescription(ent, Loc.GetString($"vg-clover-desc-{leaves}"));
        _appearance.SetData(ent, VgCloverVisuals.Leaves, leaves);
        Dirty(ent);
    }
}
