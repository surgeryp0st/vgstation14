#nullable enable
using Content.Server.Body.Components;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Content.Shared.Body.Systems;
using Content.Shared.Body.Components;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 drunkenness: alcohol ticks add up to slurring, confusion, blur and passing out; ethylredoxrazine sobers.</summary>
[TestFixture]
public sealed class VgAlcoholTest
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

    private static EntityUid Drinker(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates at)
    {
        var human = entMan.SpawnEntity("MobHuman", at);
        // The test map is vacuum.
        entMan.RemoveComponent<Content.Shared._VG.Breathing.VgBreathingComponent>(human);
        entMan.RemoveComponent<Content.Shared._VG.Temperature.VgBodyTemperatureComponent>(human);
        return human;
    }

    [Test]
    public async Task AbsintheGetsYouDrunk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var drinker = Drinker(entMan, map.GridCoords);
            var comp = entMan.GetComponent<VgStatusComponent>(drinker);
            Inject(entMan, drinker, "Absinthe", 90);

            Assert.Multiple(() =>
            {
                LifeTick(entMan, drinker);
                Assert.That(comp.Dizziness, Is.GreaterThan(0), "dizzy from the first sip");
                Assert.That(status.IsSlurring(drinker), Is.False);

                // vg13 absinthe: slurring from 25 ticks, out cold at 175.
                LifeTick(entMan, drinker, 26);
                Assert.That(status.IsSlurring(drinker), "slurring");
                Assert.That(status.IsParalysed(drinker), Is.False);

                LifeTick(entMan, drinker, 150);
                Assert.That(status.IsParalysed(drinker), "passed out");
                Assert.That(status.GetBlur(drinker), Is.GreaterThan(0));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EthylredoxrazineSobersYouUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var drinker = Drinker(entMan, map.GridCoords);
            Inject(entMan, drinker, "Vodka", 40);
            status.Slur(drinker, 10);
            status.Dizzy(drinker, 50);
            Inject(entMan, drinker, "Ethylredoxrazine", 5);
            var before = Amount(entMan, drinker, "Vodka");
            LifeTick(entMan, drinker);

            Assert.Multiple(() =>
            {
                Assert.That(status.IsSlurring(drinker), Is.False);
                // The vodka's own tick adds its dizziness back after being sobered, at most.
                Assert.That(status.GetDizziness(drinker), Is.LessThan(20));
                // 0.4 metabolised, and another REM * 2 turned to water.
                Assert.That(before - Amount(entMan, drinker, "Vodka"), Is.EqualTo(1.4f).Within(0.05f));
                Assert.That(Amount(entMan, drinker, "Water"), Is.GreaterThan(0));
            });
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task OnlyVgMetabolismRuns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid drinker = default;

        await server.WaitPost(() =>
        {
            drinker = Drinker(entMan, map.GridCoords);
            Inject(entMan, drinker, "Ethanol", 30);
        });

        // A little over two Life() ticks: SS14's organs would have metabolised several times by now.
        await pair.RunSeconds(5f);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Amount(entMan, drinker, "Ethanol"), Is.GreaterThanOrEqualTo(30 - 3 * 0.4f - 0.01f), "only vg13's 0.4 a tick");
                Assert.That(entMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>().HasStatusEffect(drinker, "Drunk"), Is.False, "SS14's drunk effect");
            });
        });

        await pair.CleanReturnAsync();
    }
}
