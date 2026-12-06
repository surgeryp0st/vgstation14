#nullable enable
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 capsaicin, frost oil and pepper spray.</summary>
[TestFixture]
public sealed class VgCapsaicinTest
{
    [Test]
    public async Task CapsaicinHeatsAndRemovesFrostOil()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);
            var blood = entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>();
            blood.TryAddToBloodstream(human, new Solution("CapsaicinOil", FixedPoint2.New(20)));
            blood.TryAddToBloodstream(human, new Solution("FrostOil", FixedPoint2.New(20)));

            // The first tick is 0, where vg13's ranges haven't started.
            Tick(entMan, human);
            Tick(entMan, human);

            var comp = entMan.GetComponent<BloodstreamComponent>(human);
            entMan.System<SharedSolutionContainerSystem>()
                .ResolveSolution(human, comp.BloodSolutionName, ref comp.BloodSolution, out var solution);
            // Two ticks of 0.4 metabolism each, and 5 units taken by the other one.
            Assert.That(solution!.GetTotalPrototypeQuantity("FrostOil").Float(), Is.LessThan(15));

            var hot = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(hot);
            blood.TryAddToBloodstream(hot, new Solution("CapsaicinOil", FixedPoint2.New(20)));
            // The same human without it, for what the vacuum of the test map does.
            var control = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(control);
            for (var i = 0; i < 2; i++)
            {
                Tick(entMan, hot);
                Tick(entMan, control);
            }

            Assert.That(entMan.GetComponent<TemperatureComponent>(hot).Temperature,
                Is.GreaterThan(entMan.GetComponent<TemperatureComponent>(control).Temperature + 0.5f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PepperSprayBlindsABareFace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var status = entMan.System<VgStatusSystem>();
            Assert.That(status.IsParalysed(human), Is.False);

            entMan.System<ReactiveSystem>()
                .ReactionEntity(human, ReactionMethod.Touch, new ReagentQuantity("condensedcapsaicin", FixedPoint2.New(5)));

            Assert.Multiple(() =>
            {
                Assert.That(status.IsParalysed(human));
                Assert.That(status.GetBlur(human), Is.GreaterThan(0));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static void Tick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }
}
