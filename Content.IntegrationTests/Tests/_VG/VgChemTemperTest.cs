using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Chemistry.Machines;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Placeable;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 chemHandC.dm: switched on by hand with a container on it, the heater adds 27000 J a 2 s tick (temperature up
///     by energy / (heat capacity * 10)), the cooler takes it away down to TCMB; the hotplate is the heater.
/// </summary>
[TestOf(typeof(VgChemTemperSystem))]
public sealed class VgChemTemperTest : InteractionTest
{
    [Test]
    public async Task HeatsAndCools()
    {
        await SpawnTarget("VgChemHeater");
        ToggleNeedPower();
        var heater = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgChemTemperComponent>(heater);

        // No container: nothing to switch on.
        await Interact();
        Assert.That(comp.Working, Is.False);

        // A beaker goes on top.
        await InteractUsing("Beaker");
        await RunTicks(5);
        var placed = SEntMan.GetComponent<ItemPlacerComponent>(heater).PlacedEntities;
        Assert.That(placed, Has.Count.EqualTo(1));
        var beaker = placed.First();

        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var proto = Server.ResolveDependency<IPrototypeManager>();
        float expected = 0;
        await Server.WaitPost(() =>
        {
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var soln, out var solution));
            solutions.TryAddReagent(soln!.Value, "Water", 50, out _);
            solutions.SetTemperature(soln.Value, 293.15f);
            expected = 293.15f + 27000f / (solution!.GetHeatCapacity(proto) * VgChemTemperSystem.CcPerU);
        });

        // A click turns it on; one tick heats it.
        await Interact();
        Assert.That(comp.Working);
        await Server.WaitPost(() => comp.NextTick = TimeSpan.Zero);
        await RunTicks(2);
        Assert.That(solutions.TryGetFitsInDispenser(beaker, out _, out var heated));
        Assert.That(heated!.Temperature, Is.EqualTo(expected).Within(0.01f), "one tick of 27000 J");

        // The cooler's energy stops at TCMB.
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                SEntMan.System<VgChemTemperSystem>().Heat(beaker, -27000, null);
            }
        });
        Assert.That(heated.Temperature, Is.EqualTo(VgChemTemperSystem.Tcmb).Within(0.01f));

        // SS14's hotplate is the heater.
        var hotplate = await SpawnEntity("ChemistryHotplate", SEntMan.GetCoordinates(TargetCoords));
        Assert.That(SEntMan.HasComponent<VgChemTemperComponent>(hotplate));
    }
}
