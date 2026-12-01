using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Fire;
using Content.Shared._VG.Input;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 attempt_heating(): a lit welder used on a fuel tank blows it up, on any intent.
/// </summary>
[TestFixture]
[TestOf(typeof(VgFuelTankSystem))]
public sealed class VgFuelTankTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase(nameof(VgKeyFunctions.VgIntentHarm))]
    [TestCase(nameof(VgKeyFunctions.VgIntentHelp))]
    public async Task LitWelderBlowsUpFuelTank(string intentKey)
    {
        await SpawnTarget("WeldingFuelTankFull");
        await PlaceInHands("Welder"); // lit

        var key = intentKey == nameof(VgKeyFunctions.VgIntentHarm) ? VgKeyFunctions.VgIntentHarm : VgKeyFunctions.VgIntentHelp;
        await PressKey(key);
        await RunTicks(5);

        await PressKey(EngineKeyFunctions.Use, cursorEntity: Target);
        await RunSeconds(1);

        Assert.That(SEntMan.Deleted(STarget), Is.True, "the fuel tank should have blown up");
    }

    [Test]
    public async Task UnlitWelderRefuels()
    {
        await SpawnTarget("WeldingFuelTankFull");
        await PlaceInHands("Welder", enableToggleable: false);

        await PressKey(EngineKeyFunctions.Use, cursorEntity: Target);
        await RunSeconds(1);

        Assert.That(SEntMan.Deleted(STarget), Is.False, "an unlit welder only refuels");
    }
}
