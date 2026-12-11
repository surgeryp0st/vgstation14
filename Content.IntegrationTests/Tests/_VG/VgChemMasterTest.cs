using System.Linq;
using Content.Server._VG.Chemistry.Machines;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 chem_master.dm: the 1000 unit buffer, pills split evenly (20 at most, 50 units each at most), bottles (4 of
///     30), the CondiMaster's 50 unit bottle and 5 unit packets, tanks beside the machine, and the buffer emptied when
///     the beaker comes out.
/// </summary>
[TestFixture]
[TestOf(typeof(VgChemMasterSystem))]
public sealed class VgChemMasterTest
{
    [Test]
    public async Task ChemMasterRules()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var masters = entMan.System<VgChemMasterSystem>();
            var slots = entMan.System<ItemSlotsSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var water = new ReagentId("Water", null);

            var machine = entMan.SpawnEntity("ChemMaster", map.GridCoords);
            var ent = new Entity<VgChemMasterComponent>(machine, entMan.GetComponent<VgChemMasterComponent>(machine));
            var buffer = masters.Buffer(machine)!.Value;
            Assert.That(buffer.Comp.Solution.MaxVolume, Is.EqualTo(FixedPoint2.New(1000)), "vg13's 1000 unit buffer");

            var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var beakerSoln, out _));
            solutions.TryAddReagent(beakerSoln!.Value, "Water", 100, out _);
            Assert.That(slots.TryInsert(machine, SharedChemMaster.InputSlotName, beaker, null));
            var container = masters.Container(machine)!.Value;

            // Container to buffer, one reagent or all of them; back to the beaker or to disposal.
            masters.Move(container, buffer, water, 10);
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(10)));
            masters.Move(container, buffer, null, 90);
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(100)));
            Assert.That(container.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));
            masters.Move(buffer, container, water, 20);
            masters.Move(buffer, null, null, 20);
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(60)), "20 back, 20 to disposal");
            Assert.That(VgChemMasterSystem.GoodNumber(500), Is.EqualTo(300), "isgoodnumber keeps typed amounts to 300");

            // Pills: the buffer split evenly, named after the main reagent, into the loaded pill bottle.
            var canister = entMan.SpawnEntity("PillCanister", map.GridCoords);
            Assert.That(slots.TryInsert(machine, SharedChemMaster.OutputSlotName, canister, null));
            ent.Comp.PillSprite = 7;
            var pills = masters.CreatePills(ent, 3, "", null);
            Assert.That(pills, Has.Count.EqualTo(3));
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(solutions.TryGetSolution(pills[0], SharedChemMaster.PillSolutionName, out _, out var pill));
            Assert.That(pill!.Volume, Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(entMan.GetComponent<MetaDataComponent>(pills[0]).EntityName, Is.EqualTo("water (20 units) pill"));
            Assert.That(entMan.GetComponent<PillComponent>(pills[0]).PillType, Is.EqualTo(6u), "pill7");
            Assert.That(entMan.GetComponent<StorageComponent>(canister).Container.ContainedEntities, Has.Count.EqualTo(3));

            // At most 50 units a pill, 20 pills.
            solutions.TryAddReagent(buffer, "Water", 200, out _);
            Assert.That(masters.CreatePills(ent, 2, "big", null), Has.Count.EqualTo(2));
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(100)), "two 50 unit pills");
            Assert.That(masters.CreatePills(ent, 100, "small", null), Has.Count.EqualTo(20));

            // Bottles: up to 4, up to 30 units each.
            solutions.TryAddReagent(buffer, "Water", 200, out _);
            var bottles = masters.CreateBottles(ent, 9, "water", null);
            Assert.That(bottles, Has.Count.EqualTo(4));
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(80)));
            Assert.That(solutions.TryGetFitsInDispenser(bottles[0], out _, out var bottle));
            Assert.That(bottle!.Volume, Is.EqualTo(FixedPoint2.New(30)));
            Assert.That(entMan.GetComponent<MetaDataComponent>(bottles[0]).EntityName, Is.EqualTo("water bottle"));

            // A tank by the machine can be drawn from.
            var tank = entMan.SpawnEntity("WaterTankFull", map.GridCoords);
            Assert.That(masters.Slurpables(ent), Does.Contain(tank));

            // Taking the beaker out empties the buffer.
            slots.TryEject(machine, SharedChemMaster.InputSlotName, null, out _);
            Assert.That(buffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));

            // CondiMaster: one 50 unit condiment bottle, packets of 5.
            var condi = entMan.SpawnEntity("VgCondiMaster", map.GridCoords);
            var condiEnt = new Entity<VgChemMasterComponent>(condi, entMan.GetComponent<VgChemMasterComponent>(condi));
            Assert.That(condiEnt.Comp.Condi);
            var condiBuffer = masters.Buffer(condi)!.Value;
            solutions.TryAddReagent(condiBuffer, "Ketchup", 100, out _);
            var condiBottles = masters.CreateBottles(condiEnt, 1, "", null);
            Assert.That(solutions.TryGetSolution(condiBottles.Single(), "food", out _, out var sauce));
            Assert.That(sauce!.Volume, Is.EqualTo(FixedPoint2.New(50)));
            var packets = masters.CreatePackets(condiEnt, 20, "ketchup", null);
            Assert.That(packets, Has.Count.EqualTo(10));
            Assert.That(condiBuffer.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero), "ten packets of 5");
            Assert.That(entMan.GetComponent<MetaDataComponent>(packets[0]).EntityName, Is.EqualTo("ketchup")); // vg13 renames a ketchup packet "ketchup"
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>The ChemMaster's window (chem_master.vgui) opens with a beaker in and draws, and its eject link gives the beaker back.</summary>
public sealed class VgChemMasterWindowTest : Interaction.InteractionTest
{
    [Test]
    public async Task OpenAndEject()
    {
        await SpawnTarget("ChemMaster");
        ToggleNeedPower();

        await InteractUsing("Beaker");
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);

        await Interact();
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(CTarget!.Value, Content.Shared._VG.VGUI.VgUiKey.Key,
                out Content.Client._VG.VGUI.VgUiBoundUserInterface? bui), "the window opened");
            Assert.That(bui!.Window!.View.Errors, Is.Empty, "the template draws without errors");
        });
        await SendBui(Content.Shared._VG.VGUI.VgUiKey.Key, new Content.Shared._VG.VGUI.VgUiActionMessage("eject", new()));
        await RunTicks(5);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Not.Null);
        AssertPrototype("Beaker", FromServer(HandSys.GetActiveItem((SPlayer, Hands))));
    }
}
