using System.Collections.Generic;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 utility chemicals: their recipes, what they do in the body, and nitroglycerin going off as it's mixed.
/// </summary>
[TestFixture]
public sealed class VgToolChemicalsTest
{
    [Test]
    public async Task Vg13Recipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            Solution Mix(params (string Reagent, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (reagent, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(amount), out _);
                }

                return soln!.Value.Comp.Solution;
            }

            var ammonia = Mix(("Hydrogen", 3), ("Nitrogen", 1));
            var bleach = Mix(("TableSalt", 2), ("SpaceCleaner", 2), ("Oxygen", 1));
            var silica = Mix(("Silicon", 1), ("Oxygen", 2));
            var glue = Mix(("Ethanol", 1), ("Nitrogen", 1), ("Carbon", 1), ("Silicon", 1));
            var pacid = Mix(("SulfuricAcid", 1), ("Chlorine", 1), ("Potassium", 1));

            Assert.Multiple(() =>
            {
                Assert.That(ammonia.GetTotalPrototypeQuantity("Ammonia").Float(), Is.EqualTo(3).Within(0.01));
                Assert.That(bleach.GetTotalPrototypeQuantity("Bleach").Float(), Is.EqualTo(2).Within(0.01));
                Assert.That(silica.GetTotalPrototypeQuantity("silica").Float(), Is.EqualTo(3).Within(0.01));
                Assert.That(glue.GetTotalPrototypeQuantity("SpaceGlue").Float(), Is.EqualTo(1).Within(0.01));
                Assert.That(pacid.GetTotalPrototypeQuantity("PolytrinicAcid").Float(), Is.EqualTo(3).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NitroglycerinExplodesAndLeavesNothing()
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
            solutions.TryAddReagent(soln!.Value, "glycerol", FixedPoint2.New(15), out _);
            solutions.TryAddReagent(soln.Value, "PolytrinicAcid", FixedPoint2.New(15), out _);
            solutions.TryAddReagent(soln.Value, "SulfuricAcid", FixedPoint2.New(15), out _);

            var mixed = soln.Value.Comp.Solution;
            Assert.Multiple(() =>
            {
                Assert.That(mixed.GetTotalPrototypeQuantity("glycerol").Float(), Is.Zero);
                Assert.That(mixed.GetTotalPrototypeQuantity("nitroglycerin").Float(), Is.Zero);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BleachBurnsThenPoisons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);
            entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                .TryAddToBloodstream(human, new Solution("Bleach", FixedPoint2.New(10)));

            // Tick 0 is toxin only; tick 1 adds the soft-tissue damage.
            for (var i = 0; i < 2; i++)
            {
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
            }

            var damage = entMan.System<DamageableSystem>().GetAllDamage(human).DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(damage.GetValueOrDefault("Toxin").Float(), Is.EqualTo(4).Within(0.01));
                // 3 * REM, less what the same Life() tick's natural wound healing takes back.
                Assert.That(damage.GetValueOrDefault("Brute").Float(), Is.GreaterThan(0.5).And.AtMost(1.5));
            });
        });

        await pair.CleanReturnAsync();
    }
}
