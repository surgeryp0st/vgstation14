using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 drinks: the drink base's dizziness on liquors, and sprinkles' recipe.
/// </summary>
[TestFixture]
public sealed class VgDrinksTest
{
    [Test]
    public async Task LiquorsMakeYouDizzierThanEthanol()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            float Dizziness(string reagent)
            {
                var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(human);
                entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                    .TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(10)));
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
                return entMan.GetComponent<VgStatusComponent>(human).Dizziness;
            }

            Assert.That(Dizziness("triplesec"), Is.GreaterThan(Dizziness("Ethanol")));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Sprinkles()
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
            solutions.TryAddReagent(soln!.Value, "Sugar", FixedPoint2.New(5), out _);
            solutions.TryAddReagent(soln.Value, "Water", FixedPoint2.New(5), out _);
            solutions.TryAddReagent(soln.Value, "Enzyme", FixedPoint2.New(1), out _);
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("sprinkles").Float(), Is.EqualTo(5).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }
}
