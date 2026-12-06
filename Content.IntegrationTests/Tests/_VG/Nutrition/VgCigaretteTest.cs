using System;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Nutrition;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Nutrition;

/// <summary>vg13's cigarettes, brands and packets (Tools/_VG/smokables/gen_cigs.py).</summary>
public sealed class VgCigaretteTest : InteractionTest
{
    private async Task RunSeconds(float seconds)
    {
        var timing = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        await RunTicks((int) MathF.Ceiling(seconds * timing.TickRate));
    }

    private bool Exists(string proto) =>
        SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == proto);

    [Test]
    public async Task PacketsHoldSixOfTheirBrand()
    {
        var pack = await SpawnEntity("VgCigPackGoldenCarp", SEntMan.GetCoordinates(PlayerCoords));
        var cig = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitAssertion(() =>
        {
            var held = SEntMan.System<SharedContainerSystem>().GetContainer(pack, "storagebase").ContainedEntities;
            Assert.That(held, Has.Count.EqualTo(6));
            Assert.That(held.All(e => SEntMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID == "VgCigaretteGoldenCarp"));

            // vg13's cigarette: 5 units of tobacco in 20, 300 ticks.
            SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(cig, "smokable", out _, out var solution);
            Assert.That(solution!.MaxVolume, Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(solution.GetTotalPrototypeQuantity("tobacco"), Is.EqualTo(FixedPoint2.New(5)));
            Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(cig).Time, Is.EqualTo(300));
            Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(held[0]).Butt?.Id, Is.EqualTo("VgCigButtGoldenCarp"));
        });
    }

    /// <summary>vg13 process(): a cigarette burns down by its smoketime and leaves its butt.</summary>
    [Test]
    public async Task BurnsDownToItsButt()
    {
        await AddAtmosphere();
        var cig = await SpawnEntity("VgCigaretteStarlight", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() => SEntMan.System<SmokingSystem>().SetSmokableState(cig, SmokableState.Lit));
        await RunSeconds(4.1f);
        // Two ticks, or three when the 2 s clock was about to strike as it was lit.
        Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(cig).Time, Is.InRange(297, 298));
        Assert.That(SEntMan.GetComponent<SmokableComponent>(cig).State, Is.EqualTo(SmokableState.Lit));

        await Server.WaitPost(() => SEntMan.GetComponent<VgSmokeTimeComponent>(cig).Time = 1);
        await RunSeconds(2.1f);
        Assert.That(SEntMan.Deleted(cig), "it burnt out");
        Assert.That(Exists("VgCigButtStarlight"), "leaving its own butt");
    }

    /// <summary>vg13 requires_oxygen: in a vacuum a cigarette goes out at once; a bidi burns on.</summary>
    [Test]
    public async Task GoesOutWithoutOxygenButABidiDoesNot()
    {
        var cig = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(PlayerCoords));
        var bidi = await SpawnEntity("VgCigaretteBidi", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.System<SmokingSystem>().SetSmokableState(cig, SmokableState.Lit);
            SEntMan.System<SmokingSystem>().SetSmokableState(bidi, SmokableState.Lit);
        });
        await RunSeconds(2.1f);
        Assert.That(SEntMan.Deleted(cig), "no oxygen, no cigarette");
        Assert.That(Exists("VgCigButt"));
        Assert.That(SEntMan.Deleted(bidi), Is.False);
        Assert.That(SEntMan.GetComponent<SmokableComponent>(bidi).State, Is.EqualTo(SmokableState.Lit));
    }
}
