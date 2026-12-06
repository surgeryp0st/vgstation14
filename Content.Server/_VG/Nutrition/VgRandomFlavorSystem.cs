using Content.Shared._VG.Nutrition;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Random;

namespace Content.Server._VG.Nutrition;

/// <summary>vg13 drinks' New() with switch(pick(...)): rolls the flavour of a <see cref="VgRandomFlavorComponent"/>.</summary>
public sealed class VgRandomFlavorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgRandomFlavorComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgRandomFlavorComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Flavors.Count == 0)
            return;
        SetFlavor(ent, _random.Next(ent.Comp.Flavors.Count));
    }

    /// <summary>Applies one flavour: its name, description, icon and contents.</summary>
    public void SetFlavor(Entity<VgRandomFlavorComponent> ent, int index)
    {
        var flavor = ent.Comp.Flavors[index];
        if (flavor.Name != null)
            _meta.SetEntityName(ent, flavor.Name);
        if (flavor.Description != null)
            _meta.SetEntityDescription(ent, flavor.Description);

        // vg13 add_reagent() stops at the container's volume, and so does this.
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out _))
        {
            foreach (var (reagent, amount) in flavor.Reagents)
                _solutions.TryAddReagent(soln.Value, reagent, amount, out _);
        }

        _appearance.SetData(ent, VgFlavorVisuals.Flavor, index);
    }
}
