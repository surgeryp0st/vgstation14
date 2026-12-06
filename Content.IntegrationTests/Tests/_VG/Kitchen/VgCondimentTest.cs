using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 condiments (VgCondimentSystem).</summary>
public sealed class VgCondimentTest : InteractionTest
{
    private string NameOf(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityName;

    private FixedPoint2 Quantity(EntityUid uid, string reagent)
    {
        var sol = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(sol.TryGetSolution(uid, "food", out _, out var solution));
        return solution!.GetTotalPrototypeQuantity(reagent);
    }

    [Test]
    public async Task PourOnFood()
    {
        await SpawnTarget("VgFoodCheesewedge");
        var food = SEntMan.GetEntity(Target!.Value);
        var before = Quantity(food, "Ketchup");

        var bottle = await PlaceInHands("VgCondimentKetchup");
        var uid = SEntMan.GetEntity(bottle);
        Assert.That(NameOf(uid), Is.EqualTo("ketchup"));
        Assert.That(SEntMan.GetComponent<VgCondimentComponent>(uid).State, Is.EqualTo("ketchup"));

        await Interact();
        Assert.That(Quantity(food, "Ketchup") - before, Is.EqualTo(FixedPoint2.New(5)));
        Assert.That(Quantity(uid, "Ketchup"), Is.EqualTo(FixedPoint2.New(45)));
        var overlays = SEntMan.GetComponent<VgCondimentOverlaysComponent>(food).Overlays;
        Assert.That(overlays, Has.Count.EqualTo(1));
        Assert.That(overlays[0].State, Is.EqualTo("ketchup"));
    }

    [Test]
    public async Task PacketBecomesTrash()
    {
        await SpawnTarget("VgFoodCheesewedge");
        var packet = SEntMan.GetEntity(await PlaceInHands("VgCondimentPacketKetchup"));
        Assert.That(NameOf(packet), Is.EqualTo("ketchup"));
        await Server.WaitPost(() =>
        {
            var transfer = SEntMan.GetComponent<SolutionTransferComponent>(packet);
            transfer.TransferAmount = FixedPoint2.New(5);
        });

        await Interact();
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(packet));
        var held = HandSys.GetActiveItem((ToServer(Player), Hands));
        Assert.That(held, Is.Not.Null);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype!.ID, Is.EqualTo("VgTrashPacketKetchup"));
    }

    [Test]
    public async Task NamedByMainReagent()
    {
        await SpawnTarget("VgCondimentBottle");
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgCondimentComponent>(uid);
        var sol = SEntMan.System<SharedSolutionContainerSystem>();

        await Server.WaitPost(() =>
        {
            Assert.That(sol.TryGetSolution(uid, "food", out var soln));
            sol.TryAddReagent(soln!.Value, "honey", 10);
        });
        Assert.That(NameOf(uid), Is.EqualTo("honey pot"));
        Assert.That(comp.State, Is.EqualTo("honey"));
        Assert.That(comp.ColorState, Is.EqualTo("honey-color"));

        await Server.WaitPost(() =>
        {
            Assert.That(sol.TryGetSolution(uid, "food", out var soln));
            sol.TryAddReagent(soln!.Value, "Water", 20);
        });
        Assert.That(NameOf(uid), Is.EqualTo("misc condiment bottle"));
        Assert.That(comp.State, Is.EqualTo("emptycondiment"));
        Assert.That(comp.ColorState, Is.Null);

        await Server.WaitPost(() =>
        {
            Assert.That(sol.TryGetSolution(uid, "food", out var soln));
            sol.RemoveAllSolution(soln!.Value);
        });
        Assert.That(NameOf(uid), Is.EqualTo("condiment bottle"));

        // SS14's shaker is vg13's.
        await Server.WaitPost(() =>
        {
            var shaker = SEntMan.SpawnEntity("FoodShakerSalt", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.GetComponent<VgCondimentComponent>(shaker).State, Is.EqualTo("saltshakersmall"));
        });
    }
}
