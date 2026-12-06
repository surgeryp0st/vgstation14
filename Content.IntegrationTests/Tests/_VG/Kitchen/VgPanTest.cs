using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 frying pan and cooktops (VgPanSystem).</summary>
public sealed class VgPanTest : InteractionTest
{
    private EntityUid? Find(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>()
            .Where(m => m.EntityPrototype?.ID == id && !m.EntityDeleted)
            .Select(m => (EntityUid?) m.Owner)
            .FirstOrDefault();

    private async Task<EntityUid> PanWith(params string[] items)
    {
        var pan = SEntMan.GetEntity(await PlaceInHands("VgPan"));
        await Server.WaitPost(() =>
        {
            var sys = SEntMan.System<VgPanSystem>();
            var comp = SEntMan.GetComponent<VgPanComponent>(pan);
            foreach (var id in items)
            {
                var item = SEntMan.SpawnEntity(id, SEntMan.GetCoordinates(TargetCoords));
                Assert.That(sys.Add((pan, comp), item, null));
            }
        });
        return pan;
    }

    private async Task AddReagent(EntityUid pan, string reagent, float amount)
    {
        await Server.WaitPost(() =>
        {
            var sol = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(sol.TryGetSolution(pan, "pan", out var soln));
            Assert.That(sol.TryAddReagent(soln!.Value, reagent, amount));
        });
    }

    private IReadOnlyList<EntityUid> Contents(EntityUid pan) =>
        SEntMan.System<SharedContainerSystem>().GetContainer(pan, "vg_pan").ContainedEntities;

    [Test]
    public async Task FriesOnGrillThenBurns()
    {
        await SpawnTarget("VgGrill");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        var grill = SEntMan.GetEntity(Target!.Value);

        var pan = await PanWith("VgFoodEgg");
        await AddReagent(pan, "TableSalt", 1);
        await AddReagent(pan, "Blackpepper", 1);
        Assert.That(SEntMan.GetComponent<VgPanComponent>(pan).Recipe?.Id, Is.EqualTo("VgRecipeFriedegg"));

        // On the grill it sits on top and the grill is busy.
        await Interact();
        Assert.That(SEntMan.GetComponent<VgCooktopComponent>(grill).Vessel, Is.EqualTo(pan));
        Assert.That(SEntMan.GetComponent<VgCookingMachineComponent>(grill).CooktopActive);

        await RunTicks(Pair.SecondsToTicks(11));
        Assert.That(Contents(pan), Has.Count.EqualTo(1));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(Contents(pan)[0]).EntityPrototype!.ID, Is.EqualTo("VgFoodFriedegg"));

        // Left on, it burns.
        await RunTicks(Pair.SecondsToTicks(11));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(Contents(pan)[0]).EntityPrototype!.ID, Is.EqualTo("VgFoodBadrecipe"));

        // A hand takes it back.
        await Interact();
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.EqualTo(pan));
        Assert.That(SEntMan.GetComponent<VgCookingMachineComponent>(grill).CooktopActive, Is.False);
    }

    [Test]
    public async Task DumpsAndPlates()
    {
        await SpawnTarget("VgTrashPlateClean");
        var pan = await PanWith("VgFoodEgg");

        // Used on a plate, what's on top of the pan goes on the plate.
        await Interact();
        Assert.That(Contents(pan), Is.Empty);
        Assert.That(Find("VgFoodCustomizableFullycustom"), Is.Not.Null);

        // Clicked on the floor, it dumps out.
        await Server.WaitPost(() =>
        {
            var comp = SEntMan.GetComponent<VgPanComponent>(pan);
            var egg = SEntMan.SpawnEntity("VgFoodEgg", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.System<VgPanSystem>().Add((pan, comp), egg, null);
        });
        await AddReagent(pan, "Water", 20);
        await Interact(null, SEntMan.GetCoordinates(PlayerCoords));
        Assert.That(Contents(pan), Is.Empty);
        var sol = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(sol.TryGetSolution(pan, "pan", out _, out var solution));
        Assert.That(solution!.Volume.Float(), Is.EqualTo(0));
    }

    [Test]
    public async Task WornPoursOver()
    {
        var pan = await PanWith("VgFoodEgg");
        await AddReagent(pan, "Water", 20);
        await Server.WaitPost(() =>
        {
            // The test mob has no inventory: a human wears it.
            var human = SEntMan.SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            var inv = SEntMan.System<InventorySystem>();
            Assert.That(inv.TryEquip(human, pan, "head", force: true));
        });
        await RunTicks(1);
        Assert.That(Contents(pan), Is.Empty);
        Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(pan, "pan", out _, out var solution));
        Assert.That(solution!.Volume.Float(), Is.EqualTo(0));
    }
}
