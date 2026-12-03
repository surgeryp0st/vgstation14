using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Status;
using Content.Shared._VG.Temperature;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's non-alcoholic drinks: adj_temp, how hot or cold a drink went down, the drink base's wake-up effects, and
///     the coffee and tea recipes.
/// </summary>
[TestFixture]
public sealed class VgSoftDrinksTest
{
    private static EntityUid Human(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates coords)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        // Only the drinks move the temperature.
        entMan.RemoveComponent<VgBodyTemperatureComponent>(human);
        return human;
    }

    private static void LifeTick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    private static void Inject(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
            .TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
    }

    private static float Temperature(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<TemperatureComponent>(uid).Temperature;
    }

    [Test]
    public async Task AdjTempWarmsAndCools()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var temperature = entMan.System<SharedTemperatureSystem>();

            // Coffee: adj_temp 20, max_temp_adj 20: +30 a tick, no further than 330.055.
            var coffee = Human(entMan, map.GridCoords);
            temperature.VgSetTemperature(coffee, 310);
            Inject(entMan, coffee, "Coffee", 5);
            LifeTick(entMan, coffee);
            Assert.That(Temperature(entMan, coffee), Is.EqualTo(330.055f).Within(0.01));

            // Ice: adj_temp -5, max_temp_adj 4: -7.5 a tick, no lower than 306.055.
            var ice = Human(entMan, map.GridCoords);
            temperature.VgSetTemperature(ice, 310);
            Inject(entMan, ice, "Ice", 5);
            LifeTick(entMan, ice);
            Assert.That(Temperature(entMan, ice), Is.EqualTo(306.055f).Within(0.01));

            // Already past the limit: nothing happens.
            var warm = Human(entMan, map.GridCoords);
            temperature.VgSetTemperature(warm, 340);
            Inject(entMan, warm, "Coffee", 5);
            LifeTick(entMan, warm);
            Assert.That(Temperature(entMan, warm), Is.EqualTo(340).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HotDrinksWarmYou()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(VgIngestionSystem.ConsumedTemperature(260), Is.EqualTo(-3));
                Assert.That(VgIngestionSystem.ConsumedTemperature(278), Is.EqualTo(-1.5f));
                Assert.That(VgIngestionSystem.ConsumedTemperature(293.15f), Is.EqualTo(0));
                Assert.That(VgIngestionSystem.ConsumedTemperature(313.15f), Is.EqualTo(10).Within(0.01));
                Assert.That(VgIngestionSystem.ConsumedTemperature(400), Is.EqualTo(20));
            });

            var human = Human(entMan, map.GridCoords);
            entMan.System<SharedTemperatureSystem>().VgSetTemperature(human, 310);
            var hot = new Solution("Water", FixedPoint2.New(5)) { Temperature = 400 };
            Assert.That(entMan.System<VgIngestionSystem>().TryIngest(human, hot));
            Assert.That(entMan.GetComponent<VgMetabolismComponent>(human).ConsumedTemperature["Water"], Is.EqualTo(20));

            // Half as much again at room temperature averages it down by a third.
            Assert.That(entMan.System<VgIngestionSystem>().TryIngest(human, new Solution("Water", FixedPoint2.New(2.5))));
            Assert.That(entMan.GetComponent<VgMetabolismComponent>(human).ConsumedTemperature["Water"], Is.EqualTo(40f / 3).Within(0.01));

            LifeTick(entMan, human);
            Assert.That(Temperature(entMan, human), Is.GreaterThan(310));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoffeeWakesYouUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var human = Human(entMan, map.GridCoords);
            status.AdjustDrowsiness(human, 10);
            status.AddSleeping(human, 10);
            Inject(entMan, human, "CafeLatte", 5);
            LifeTick(entMan, human);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VgStatusComponent>(human).Drowsiness, Is.LessThanOrEqualTo(7));
                Assert.That(status.IsAsleep(human), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChifirPurgesTheRest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = Human(entMan, map.GridCoords);
            Inject(entMan, human, "chifir", 5);
            Inject(entMan, human, "Nutriment", 10);
            LifeTick(entMan, human);

            // 3 * REM purged and 0.2 metabolised.
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(human, "bloodstream", out _, out var chemicals));
            Assert.That(chemicals!.GetTotalPrototypeQuantity("Nutriment").Float(), Is.EqualTo(8.3f).Within(0.01));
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

            var latte = Mix(("Coffee", 5), ("Water", 5), ("Milk", 10));
            var kahlua = Mix(("Coffee", 5), ("Sugar", 5), ("Enzyme", 5));
            var chifir = Mix(("Tea", 5), ("redtea", 5), ("GreenTea", 5));
            var nuka = Mix(("Cola", 6), ("Uranium", 1));
            var icedTea = Mix(("Tea", 3), ("Ice", 1));

            Assert.Multiple(() =>
            {
                Assert.That(latte.GetTotalPrototypeQuantity("CafeLatte").Float(), Is.EqualTo(20).Within(0.01));
                Assert.That(kahlua.GetTotalPrototypeQuantity("CoffeeLiqueur").Float(), Is.EqualTo(5).Within(0.01));
                Assert.That(kahlua.GetTotalPrototypeQuantity("Enzyme").Float(), Is.EqualTo(5).Within(0.01));
                Assert.That(chifir.GetTotalPrototypeQuantity("chifir").Float(), Is.EqualTo(15).Within(0.01));
                Assert.That(nuka.GetTotalPrototypeQuantity("NuclearCola").Float(), Is.EqualTo(6).Within(0.01));
                Assert.That(icedTea.GetTotalPrototypeQuantity("IcedTea").Float(), Is.EqualTo(4).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
