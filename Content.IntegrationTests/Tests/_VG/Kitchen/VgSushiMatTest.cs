using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Item;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 /obj/item/sushimat (VgSushiMatSystem), and the microwave SS14 lets you carry.</summary>
public sealed class VgSushiMatTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task RiceThenAnIngredientRollsSushi()
    {
        await SpawnTarget("VgSushiMat");
        var mat = SEntMan.GetComponent<VgSushiMatComponent>(SEntMan.GetEntity(Target!.Value));
        var mats = SEntMan.System<VgSushiMatSystem>();

        // Every recipe that is boiled rice and one other thing rolls on the mat.
        await Server.WaitAssertion(() =>
        {
            var shrimp = SEntMan.SpawnEntity("VgFoodBoiledShrimp", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(mats.Rolls(shrimp)?.Id, Is.EqualTo("VgFoodMultispawnerSushiEbi"));
            Assert.That(mats.Rolls(SEntMan.SpawnEntity("VgFoodBoiledrice", SEntMan.GetCoordinates(TargetCoords))), Is.Null);
            SEntMan.DeleteEntity(shrimp);
        });
        await RunTicks(1);
        var riceBefore = Count("VgFoodBoiledrice");

        // No rice, no sushi: the shrimp stays in hand.
        await InteractUsing("VgFoodBoiledShrimp");
        Assert.That(Count("VgFoodBoiledShrimp"), Is.EqualTo(1));
        await DeleteHeldEntity();

        await InteractUsing("VgFoodBoiledrice");
        Assert.That(mat.Rice, Is.EqualTo(3), "a bowl of rice is three batches");
        Assert.That(Count("VgFoodBoiledrice"), Is.EqualTo(riceBefore));

        await InteractUsing("VgFoodBoiledShrimp");
        Assert.That(mat.Rice, Is.EqualTo(2));
        Assert.That(Count("VgFoodBoiledShrimp"), Is.Zero);
        var sushi = SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID.Contains("SushiEbi") == true);
        Assert.That(sushi, Is.Zero, "it takes a moment to roll");
        await RunTicks(Pair.SecondsToTicks(2));
        sushi = SEntMan.EntityQuery<MetaDataComponent>()
            .Count(m => m.EntityPrototype?.ID.Contains("SushiEbi") == true && !m.EntityDeleted);
        Assert.That(sushi, Is.GreaterThan(0), "the sushi lands by the mat");
    }

    /// <summary>Kept from SS14 (the user, 2026-12-06): a microwave is an item, held in both hands.</summary>
    [Test]
    public async Task MicrowaveIsPickedUp()
    {
        await SpawnTarget("KitchenMicrowave");
        var microwave = SEntMan.GetEntity(Target!.Value);
        Assert.That(SEntMan.HasComponent<ItemComponent>(microwave));
        Assert.That(SEntMan.HasComponent<VgMicrowaveComponent>(microwave));
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().Unanchor(microwave));
        await Pickup();
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.EqualTo(microwave));
    }
}
