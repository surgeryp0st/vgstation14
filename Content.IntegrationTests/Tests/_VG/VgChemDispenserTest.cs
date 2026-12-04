using Content.Server._VG.Chemistry.Machines;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 chem dispenser: reagents made from energy, 10 units a point, limited by the amount, the energy left and the
///     container's space.
/// </summary>
[TestFixture]
[TestOf(typeof(VgChemDispenserSystem))]
public sealed class VgChemDispenserTest
{
    [Test]
    public async Task DispensesFromEnergy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var dispensers = entMan.System<VgChemDispenserSystem>();
            var slots = entMan.System<ItemSlotsSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            var dispenser = entMan.SpawnEntity("ChemDispenser", map.GridCoords);
            var comp = entMan.GetComponent<VgChemDispenserComponent>(dispenser);
            Assert.That(comp.Energy, Is.EqualTo(100), "a mapped dispenser starts full");
            Assert.That(comp.Reagents, Has.Count.EqualTo(22), "vg13's list, tungsten included");

            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(slots.TryInsert(dispenser, SharedReagentDispenser.OutputSlotName, beaker, null));

            Assert.That(dispensers.Dispense((dispenser, comp), "Water"), Is.EqualTo(FixedPoint2.New(30)), "the default 30 units");
            Assert.That(comp.Energy, Is.EqualTo(97).Within(0.01f), "a point per 10 units");
            Assert.That(dispensers.Dispense((dispenser, comp), "Plasma"), Is.EqualTo(FixedPoint2.Zero), "not on its list");

            comp.Energy = 1;
            Assert.That(dispensers.Dispense((dispenser, comp), "Sugar"), Is.EqualTo(FixedPoint2.New(10)), "10 units a point");
            Assert.That(comp.Energy, Is.EqualTo(0).Within(0.01f));
            Assert.That(dispensers.Dispense((dispenser, comp), "Sugar"), Is.EqualTo(FixedPoint2.Zero), "no energy, nothing");

            comp.Energy = 100;
            comp.Amount = 100;
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out _, out var solution));
            var space = solution!.AvailableVolume;
            Assert.That(dispensers.Dispense((dispenser, comp), "Carbon"), Is.EqualTo(space), "only what fits in the beaker");
            Assert.That(solution.AvailableVolume, Is.EqualTo(FixedPoint2.Zero));

            // The bar dispensers: vg13's lists, the brewer's drinks hot, the soda dispenser's ice at 0 C.
            foreach (var (proto, reagent, temperature) in new[] { ("SodaDispenser", "Ice", 273.15f), ("BoozeDispenser", "Beer", 293.15f), ("VgBrewer", "Coffee", 373.15f) })
            {
                var bar = entMan.SpawnEntity(proto, map.GridCoords);
                var barComp = entMan.GetComponent<VgChemDispenserComponent>(bar);
                var glass = entMan.SpawnEntity("Beaker", map.GridCoords);
                Assert.That(slots.TryInsert(bar, SharedReagentDispenser.OutputSlotName, glass, null), proto);
                Assert.That(dispensers.Dispense((bar, barComp), reagent), Is.EqualTo(FixedPoint2.New(30)), proto);
                Assert.That(solutions.TryGetFitsInDispenser(glass, out _, out var drink));
                Assert.That(drink!.Temperature, Is.EqualTo(temperature).Within(0.5f), proto);
            }

            var condiments = entMan.SpawnEntity("VgCondimentDispenser", map.GridCoords);
            Assert.That(entMan.GetComponent<VgChemDispenserComponent>(condiments).MaxEnergy, Is.EqualTo(30));

            var built = entMan.SpawnEntity("ChemDispenserEmpty", map.GridCoords);
            var builtComp = entMan.GetComponent<VgChemDispenserComponent>(built);
            Assert.That(builtComp.Energy, Is.EqualTo(0));
            Assert.That(builtComp.MaxEnergy, Is.EqualTo(50));
        });

        await pair.CleanReturnAsync();
    }
}
