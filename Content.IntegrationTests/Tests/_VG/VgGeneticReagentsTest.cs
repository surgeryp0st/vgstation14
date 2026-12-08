#nullable enable
using Content.Server._VG.Genetics;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Life;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 ryetalyn, combat nanobots and squash.</summary>
[TestFixture]
public sealed class VgGeneticReagentsTest
{
    private static void LifeTick(IEntityManager entMan, EntityUid uid, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            var ev = new VgLifeTickEvent(1);
            entMan.EventBus.RaiseLocalEvent(uid, ref ev);
        }
    }

    private static void Inject(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>().TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
    }

    private static float Amount(IEntityManager entMan, EntityUid uid, string reagent)
    {
        var bloodstream = entMan.GetComponent<BloodstreamComponent>(uid);
        entMan.System<SharedSolutionContainerSystem>().ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals);
        return chemicals!.GetTotalPrototypeQuantity(reagent).Float();
    }

    private static void SetAmount(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        var bloodstream = entMan.GetComponent<BloodstreamComponent>(uid);
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals);
        solutions.RemoveReagent(bloodstream.BloodSolution!.Value, reagent, chemicals!.GetTotalPrototypeQuantity(reagent));
        if (amount > 0)
            Inject(entMan, uid, reagent, amount);
    }

    private static EntityUid Human(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates at)
    {
        var human = entMan.SpawnEntity("MobHuman", at);
        // The test map is vacuum.
        entMan.RemoveComponent<Content.Shared._VG.Breathing.VgBreathingComponent>(human);
        entMan.RemoveComponent<Content.Shared._VG.Temperature.VgBodyTemperatureComponent>(human);
        return human;
    }

    /// <summary>Ryetalyn turns off a gene that isn't natural.</summary>
    [Test]
    public async Task RyetalynCuresGenes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var proto = server.ResolveDependency<IPrototypeManager>();
            var mob = Human(entMan, map.GridCoords);
            var ent = (mob, entMan.GetComponent<VgDnaComponent>(mob));
            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneClumsy")), true);
            genetics.DomutCheck(ent);
            Assert.That(genetics.HasGene(mob, "VgGeneClumsy"));

            Inject(entMan, mob, "ryetalyn", 5);
            LifeTick(entMan, mob);
            Assert.That(genetics.HasGene(mob, "VgGeneClumsy"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     5 to 15 units of combat nanobots hulk you out; under 4.6 the hulk ends and the nanobots burn out; 15 or more
    ///     gib you.
    /// </summary>
    [Test]
    public async Task CombatNanobotsHulkYouOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mob = Human(entMan, map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(mob);
            Inject(entMan, mob, "comnanobots", 10);
            LifeTick(entMan, mob);
            Assert.That(dna.Mutations, Does.Contain(VgMutations.Hulk));

            SetAmount(entMan, mob, "comnanobots", 3);
            LifeTick(entMan, mob);
            Assert.That(dna.Mutations, Does.Not.Contain(VgMutations.Hulk));
            Assert.That(Amount(entMan, mob, "comnanobots"), Is.Zero, "burnt out");

            var other = Human(entMan, map.GridCoords);
            Inject(entMan, other, "comnanobots", 16);
            LifeTick(entMan, other);
            Assert.That(entMan.Deleted(other) || entMan.IsQueuedForDeletion(other), "torn apart");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Squash hurts a non-dwarf's bones for 15 ticks, then makes them a dwarf until it's gone.</summary>
    [Test]
    public async Task SquashMakesADwarf()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var mob = Human(entMan, map.GridCoords);
            Inject(entMan, mob, "squash", 5);
            LifeTick(entMan, mob, 10);
            Assert.That(genetics.HasGene(mob, "VgGeneMidget"), Is.False);
            LifeTick(entMan, mob, 8);
            Assert.That(genetics.HasGene(mob, "VgGeneMidget"), "a dwarf");

            SetAmount(entMan, mob, "squash", 0);
            LifeTick(entMan, mob);
            Assert.That(genetics.HasGene(mob, "VgGeneMidget"), Is.False, "back to size");
        });

        await pair.CleanReturnAsync();
    }
}
