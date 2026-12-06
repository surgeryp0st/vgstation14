using System.Collections.Generic;
using Content.Server.Body.Components;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 drugs and toxins: zombie powder's recipe and stun, and the slow poisons doing nothing early on.
/// </summary>
[TestFixture]
public sealed class VgDrugsToxinsTest
{
    private static EntityUid Dosed(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates coords, string reagent, float amount)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
            .TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(amount)));
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(human, ref ev);
        return human;
    }

    private static float Toxin(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault("Toxin").Float();
    }

    [Test]
    public async Task ZombiePowder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "CarpoToxin", FixedPoint2.New(5), out _);
            solutions.TryAddReagent(soln.Value, "stoxin", FixedPoint2.New(5), out _);
            solutions.TryAddReagent(soln.Value, "Copper", FixedPoint2.New(5), out _);
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("zombiepowder").Float(), Is.EqualTo(2).Within(0.01));

            var human = Dosed(entMan, map.GridCoords, "zombiepowder", 5);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<StunnedComponent>(human));
                Assert.That(Toxin(entMan, human), Is.EqualTo(0.25).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlowPoisonsWaitTheirTurn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var amanitin = Dosed(entMan, map.GridCoords, "amanitin", 2);
            var spiritbreaker = Dosed(entMan, map.GridCoords, "spiritbreaker", 5);
            Assert.Multiple(() =>
            {
                Assert.That(Toxin(entMan, amanitin), Is.Zero);
                Assert.That(Toxin(entMan, spiritbreaker), Is.Zero);
            });
        });

        await pair.CleanReturnAsync();
    }
}
