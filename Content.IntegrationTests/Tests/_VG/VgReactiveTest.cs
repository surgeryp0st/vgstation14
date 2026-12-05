using System.Linq;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 reactive chemicals (reactive.yml): aminomicin and the mobs it grows out of nutriment.</summary>
[TestFixture]
public sealed class VgReactiveTest
{
    [Test]
    public async Task SynthmobsAndRecipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Mix(string product, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("BluespaceBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            int Count(string proto) =>
                entMan.AllEntities<MetaDataComponent>().Count(e => e.Comp.EntityPrototype?.ID == proto);

            Assert.Multiple(() =>
            {
                Assert.That(Mix("UnstableMutagen", ("Radium", 1), ("Phosphorus", 1), ("Chlorine", 1)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("aminomicin", ("clonexadone", 1), ("UnstableMutagen", 1), ("Enzyme", 1)), Is.EqualTo(1).Within(0.01));
                Assert.That(Mix("blackcolor", ("colorful_reagent", 1), ("Carbon", 1)), Is.EqualTo(2).Within(0.01));
            });

            // Two units of aminomicin into nutriment: two mice.
            var mice = Count("MobMouse");
            Mix("aminomicin", ("Nutriment", 6), ("aminomicin", 2));
            Assert.That(Count("MobMouse"), Is.EqualTo(mice + 2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SnacksHoldTheirReagents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Has(string food, string reagent)
            {
                var uid = entMan.SpawnEntity(food, map.GridCoords);
                Assert.That(solutions.TryGetSolution(uid, "food", out var soln, out _));
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Has("VgFoodClownburger", "honkserum"), Is.EqualTo(6).Within(0.01));
                Assert.That(Has("VgFoodZamitos", "zamspices"), Is.EqualTo(5).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
