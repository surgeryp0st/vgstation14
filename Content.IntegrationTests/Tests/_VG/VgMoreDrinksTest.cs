using System.Linq;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's drinks and cocktails SS14 doesn't have: karmotrine cocktails, ciders, the cinnamon whisky drinks and the
///     rest, with their recipes and effects.
/// </summary>
[TestFixture]
public sealed class VgMoreDrinksTest
{
    private static EntityUid Mob(IEntityManager entMan, EntityCoordinates coords, string reagent, float amount)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(amount)));
        return human;
    }

    private static void Tick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    private static int Count(IEntityManager entMan, string proto)
    {
        return entMan.AllEntities<MetaDataComponent>().Count(e => e.Comp.EntityPrototype?.ID == proto);
    }

    [Test]
    public async Task InTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();

            // Bad Touch: hallucinating at least 10, and 5 halloss a tick.
            var touch = Mob(entMan, map.GridCoords, "bad_touch", 5);
            Tick(entMan, touch);
            Assert.That(status.GetHallucination(touch), Is.GreaterThan(5)); // set to 10, then the tick wears 2 off
            Assert.That(entMan.GetComponent<VgStatusComponent>(touch).Halloss, Is.GreaterThan(0));

            // Electric Sheep: sparks every tick.
            var sparks = Count(entMan, "EffectSparks");
            var sheep = Mob(entMan, map.GridCoords, "electric_sheep", 5);
            Tick(entMan, sheep);
            Assert.That(Count(entMan, "EffectSparks"), Is.GreaterThan(sparks));

            // Beepsky Classic: anyone but security is stunned.
            var beepsky = Mob(entMan, map.GridCoords, "beepsky_classic", 5);
            Tick(entMan, beepsky);
            Assert.That(entMan.HasComponent<StunnedComponent>(beepsky));

            // Spiders: a spider for every 4 units.
            var spiders = Count(entMan, "MobSpiderSpace");
            var spider = Mob(entMan, map.GridCoords, "spiders", 5);
            Tick(entMan, spider);
            Assert.That(Count(entMan, "MobSpiderSpace"), Is.EqualTo(spiders + 1));

            // Rags to Riches: cash, 30% of the time.
            var rich = Mob(entMan, map.GridCoords, "ragstoriches", 50);
            for (var i = 0; i < 40 && Count(entMan, "SpaceCash") == 0; i++)
            {
                Tick(entMan, rich);
            }
            Assert.That(Count(entMan, "SpaceCash"), Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GravitationalSinguloCollapses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid drinker = default;
        await server.WaitAssertion(() =>
        {
            drinker = Mob(entMan, map.GridCoords, "gravitationalsingulo", 5);
            entMan.GetComponent<VgMetabolismComponent>(drinker).Ticks["gravitationalsingulo"] = 100;
            Tick(entMan, drinker);
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            // Nobody's at home in a test mob: a singularity toy and gibs.
            Assert.That(entMan.Deleted(drinker));
            Assert.That(Count(entMan, "SingularityToy"), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Recipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Mix(string product, float temperature, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                if (temperature > 0)
                    solutions.SetTemperature(soln!.Value, temperature);
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mix("cider", 0, ("Enzyme", 5), ("JuiceApple", 10)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("snakebite", 0, ("Beer", 5), ("cider", 5)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("sangria", 0, ("Wine", 2), ("JuiceOrange", 1), ("SodaWater", 1)), Is.EqualTo(4).Within(0.01));
                Assert.That(Mix("ragstoriches", 0, ("Vodka", 1), ("Cognac", 1), ("karmotrine", 3)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("etank", 0, ("Coffee", 1), ("Iron", 1), ("Lithium", 1), ("WeldingFuel", 1), ("Aluminium", 1)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("Mimosa", 0, ("Champagne", 1), ("JuiceOrange", 1)), Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("ChangelingSting", 0, ("ScrewdriverCocktail", 1), ("JuiceLime", 1), ("JuiceLemon", 1)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("HotCocoa", 340, ("Milk", 5), ("CocoaPowder", 1)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("hot_coco_subhuman", 360, ("Water", 2), ("CocoaPowder", 1)), Is.EqualTo(2).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
