using Content.Server._VG.Chemistry.Tools;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's small chemistry tools: thermometer.dm, mortar.dm, electrolyzer.dm and centrifuge.dm.</summary>
[TestFixture]
public sealed class VgChemToolsTest
{
    [Test]
    public async Task Tools()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var containers = entMan.System<SharedContainerSystem>();

            // Thermometer: a mercury one reads to the nearest 5 C, the electronic one exactly.
            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var beakerSoln, out _));
            solutions.TryAddReagent(beakerSoln!.Value, "Water", 10, out _);
            solutions.SetTemperature(beakerSoln.Value, 273.15f + 22f);
            var thermometers = entMan.System<VgThermometerSystem>();
            var mercury = entMan.SpawnEntity("VgThermometer", map.GridCoords);
            var digital = entMan.SpawnEntity("VgThermometerElectronic", map.GridCoords);
            Assert.That(thermometers.Read((mercury, entMan.GetComponent<VgThermometerComponent>(mercury)), 295.15f, null), Does.StartWith("20 "));
            Assert.That(thermometers.Read((digital, entMan.GetComponent<VgThermometerComponent>(digital)), 295.15f, null), Does.Contain("295.15"));

            // Mortar: one sheet off a stack crushes into 20 iron; produce juices; a soda can crushes into aluminium.
            var mortarUid = entMan.SpawnEntity("VgMortar", map.GridCoords);
            var mortar = new Entity<VgMortarComponent>(mortarUid, entMan.GetComponent<VgMortarComponent>(mortarUid));
            var mortars = entMan.System<VgMortarSystem>();
            Assert.That(solutions.TryGetSolution(mortarUid, "mortar", out var bowl, out var bowlSolution));

            Assert.That(containers.Insert(entMan.SpawnEntity("SheetSteel1", map.GridCoords), mortar.Comp.Crushable));
            mortars.Crush(mortar, null);
            Assert.That(bowlSolution!.GetTotalPrototypeQuantity("Iron"), Is.EqualTo(FixedPoint2.New(20)));

            Assert.That(containers.Insert(entMan.SpawnEntity("DrinkColaCan", map.GridCoords), mortar.Comp.Crushable));
            mortars.Crush(mortar, null);
            Assert.That(bowlSolution.GetTotalPrototypeQuantity("Aluminium"), Is.EqualTo(FixedPoint2.New(10)));

            Assert.That(containers.Insert(entMan.SpawnEntity("FoodApple", map.GridCoords), mortar.Comp.Crushable));
            mortars.Crush(mortar, null);
            Assert.That(bowlSolution.GetTotalPrototypeQuantity("JuiceApple"), Is.EqualTo(FixedPoint2.New(5)));
            solutions.RemoveAllSolution(bowl!.Value);

            // Electrolyzer: 20u of space cleaner (ammonia + water -> 2) is 10 reactions, 30 charge each.
            var electrolyzerUid = entMan.SpawnEntity("VgElectrolyzer", map.GridCoords);
            var electrolyzer = new Entity<VgElectrolyzerComponent>(electrolyzerUid, entMan.GetComponent<VgElectrolyzerComponent>(electrolyzerUid));
            var active = entMan.SpawnEntity("Beaker", map.GridCoords);
            var empty = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetFitsInDispenser(active, out var activeSoln, out var activeSolution));
            Assert.That(solutions.TryGetFitsInDispenser(empty, out _, out var emptySolution));
            solutions.TryAddReagent(activeSoln!.Value, "SpaceCleaner", 20, out _);
            Assert.That(containers.Insert(active, electrolyzer.Comp.Containers));
            Assert.That(containers.Insert(empty, electrolyzer.Comp.Containers));
            var cell = entMan.SpawnEntity("PowerCellHigh", map.GridCoords);
            var battery = entMan.System<SharedBatterySystem>();
            var charge = battery.GetCharge((cell, null));
            Assert.That(entMan.System<VgElectrolyzerSystem>().Electrolyze(electrolyzer, cell, null));
            Assert.That(activeSolution!.GetTotalPrototypeQuantity("SpaceCleaner"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(activeSolution.GetTotalPrototypeQuantity("Ammonia"), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(emptySolution!.GetTotalPrototypeQuantity("Water"), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(battery.GetCharge((cell, null)), Is.EqualTo(charge - 300).Within(0.01f));

            // Centrifuge: each reagent into its own passive container, the active one plops out empty.
            var centrifugeUid = entMan.SpawnEntity("VgCentrifuge", map.GridCoords);
            var centrifuge = new Entity<VgCentrifugeComponent>(centrifugeUid, entMan.GetComponent<VgCentrifugeComponent>(centrifugeUid));
            var mix = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(solutions.TryGetFitsInDispenser(mix, out var mixSoln, out var mixSolution));
            solutions.TryAddReagent(mixSoln!.Value, "Iron", 5, out _);
            solutions.TryAddReagent(mixSoln.Value, "Copper", 7, out _);
            var first = entMan.SpawnEntity("Beaker", map.GridCoords);
            var second = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(containers.Insert(first, centrifuge.Comp.Cans));
            Assert.That(containers.Insert(second, centrifuge.Comp.Cans));
            Assert.That(containers.Insert(mix, centrifuge.Comp.Active));
            entMan.System<VgCentrifugeSystem>().Flush(centrifuge, null);
            Assert.That(solutions.TryGetFitsInDispenser(first, out _, out var firstSolution));
            Assert.That(solutions.TryGetFitsInDispenser(second, out _, out var secondSolution));
            Assert.That(firstSolution!.GetTotalPrototypeQuantity("Iron"), Is.EqualTo(FixedPoint2.New(5)));
            Assert.That(secondSolution!.GetTotalPrototypeQuantity("Copper"), Is.EqualTo(FixedPoint2.New(7)));
            Assert.That(mixSolution!.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(centrifuge.Comp.Active.ContainedEntity, Is.Null, "the empty active container plops out");
            Assert.That(centrifuge.Comp.Cans.ContainedEntities, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }
}
