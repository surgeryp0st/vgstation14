using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Storage;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 plant bag (bags.dm) and botany gear belt (belt.dm).</summary>
public sealed class VgPlantBagTest : InteractionTest
{
    /// <summary>vg13 attack_self() → quick_empty(): a bag used in hand empties onto your tile.</summary>
    [Test]
    public async Task BagUsedInHandEmptiesOntoYourTile()
    {
        var bag = await PlaceInHands("PlantBag");
        await Server.WaitPost(() =>
        {
            var storage = SEntMan.System<SharedStorageSystem>();
            for (var i = 0; i < 3; i++)
            {
                var apple = SEntMan.SpawnEntity("VgProduceApple", SEntMan.GetCoordinates(PlayerCoords));
                Assert.That(storage.Insert(ToServer(bag), apple, out _, playSound: false));
            }
        });
        await RunTicks(1);
        await UseInHand();
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StorageComponent>(ToServer(bag)).Container.ContainedEntities, Is.Empty);
            var containers = SEntMan.System<SharedContainerSystem>();
            var apples = SEntMan.AllEntities<Content.Shared._VG.Botany.Hydroponics.VgGrownComponent>()
                .Where(a => !containers.IsEntityInContainer(a)).ToList();
            Assert.That(apples, Has.Count.EqualTo(3), "the apples are on the floor");
        });
    }

    [Test]
    public async Task BagColourCanBeChanged()
    {
        var bag = await PlaceInHands("PlantBag");
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(bag);
            SEntMan.System<VgBagSystem>().SetColour((uid, SEntMan.GetComponent<VgPlantBagComponent>(uid)), "cyan red stripe");
            Assert.That(SEntMan.System<SharedAppearanceSystem>().TryGetData<string>(uid, VgPlantBagVisuals.State, out var state));
            Assert.That(state, Is.EqualTo("cyan red stripe"));
        });
    }

    /// <summary>vg13 belt/botanist holds the plant analyzer, plant bags and botany tools.</summary>
    [Test]
    public async Task BotanyBeltHoldsTheGear()
    {
        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.System<SharedStorageSystem>();
            var belt = SEntMan.SpawnEntity("ClothingBeltPlant", SEntMan.GetCoordinates(PlayerCoords));
            foreach (var id in new[] { "PlantAnalyzer", "PlantBag", "HydroponicsToolClippers", "HydroponicsToolMiniHoe", "HydroponicsToolSpade", "HydroponicsToolHatchet" })
            {
                var item = SEntMan.SpawnEntity(id, SEntMan.GetCoordinates(PlayerCoords));
                Assert.That(storage.Insert(belt, item, out _, playSound: false), $"{id} goes in the botany belt");
            }
        });
    }
}
