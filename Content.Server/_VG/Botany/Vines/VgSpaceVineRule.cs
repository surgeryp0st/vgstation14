using Content.Server._VG.Botany.Hydroponics;
using Content.Server.StationEvents.Events;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Vines;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Vines;

/// <summary>
///     vg13 spacevine_infestation(): a fully grown patch of a new, random line of space vines. The stronger the roll,
///     the nastier it is: blood-sucking, acid, mangling, woody, then thorns and stings.
/// </summary>
[RegisterComponent, Access(typeof(VgSpaceVineRule))]
public sealed partial class VgSpaceVineRuleComponent : Component
{
    [DataField]
    public int PotencyMin = 70;

    [DataField]
    public int PotencyMax = 100;

    [DataField]
    public int MaturationMin = 2;

    [DataField]
    public int MaturationMax = 6;
}

public sealed class VgSpaceVineRule : StationEventSystem<VgSpaceVineRuleComponent>
{
    [Dependency] private VgHydroTraySystem _tray = default!;
    [Dependency] private VgVineSystem _vines = default!;

    protected override void Started(Entity<VgSpaceVineRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        if (!Station.TryFindRandomTile(out var tile, out _, out var grid, out var coords))
            return;

        var seed = MakeSeed(ent.Comp1);
        var vine = _vines.SpawnVine(coords, seed, null, startMature: true);
        _vines.Process((vine, Comp<VgVineComponent>(vine)));
        Sawmill.Info($"Space vines ({seed.DisplayName}) spawned at {tile} on {grid}");
    }

    public VgSeedData MakeSeed(VgSpaceVineRuleComponent comp, int? strength = null)
    {
        var seed = _tray.CreateRandomSeed(true);
        seed.Spread = 2;
        seed.Potency = RobustRandom.Next(comp.PotencyMin, comp.PotencyMax + 1);
        seed.Maturation = RobustRandom.Next(comp.MaturationMin, comp.MaturationMax + 1);
        seed.Chems = new();

        var roll = strength ?? RobustRandom.Next(1, 101);
        if (roll > 20)
            seed.Hematophage = true;
        if (roll > 50)
            seed.Chems.Add(new VgSeedChem { Reagent = "formic_acid", Amount = RobustRandom.Next(1, 6), Divisor = RobustRandom.Next(5, 11) });
        if (roll > 70)
            seed.Voracious = 2;
        if (roll > 80)
            seed.Ligneous = true;
        if (roll > 90)
        {
            seed.Thorny = true;
            seed.Stinging = true;
        }

        return seed;
    }
}
