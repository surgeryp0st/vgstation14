using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Storage;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's clothing for the vending machines (Tools/_VG/clothing/gen_clothing.py).</summary>
public sealed class VgVendingClothingTest : InteractionTest
{
    /// <summary>A generated piece goes on in its slot and carries vg13's armor.</summary>
    [Test]
    public async Task WornWithVg13Armor()
    {
        var helmet = await SpawnEntity("VgClothingHeadHelmetSamurai", SEntMan.GetCoordinates(PlayerCoords));
        var robe = await SpawnEntity("VgClothingSuitChickensuit", SEntMan.GetCoordinates(PlayerCoords));
        var mask = await SpawnEntity("VgClothingMaskGasMonkeymask", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(SPlayer, helmet, "head", force: true));
            Assert.That(inventory.TryEquip(SPlayer, robe, "outerClothing", force: true));
            Assert.That(inventory.TryEquip(SPlayer, mask, "mask", force: true));

            var vg = SEntMan.System<VgClothingSystem>().Get(helmet);
            Assert.That(vg, Is.Not.Null);
            Assert.That(vg!.Get(VgArmorType.Melee), Is.EqualTo(40));
            Assert.That(vg.Coverage, Does.Contain(VgBodyParts.Head));
            // vg13's costume masks are gas masks.
            Assert.That(SEntMan.HasComponent<Content.Shared.Atmos.Components.BreathToolComponent>(mask));
        });
    }

    /// <summary>Every clothing box holds its whole outfit, and a smart-box is gone with its last item.</summary>
    [Test]
    public async Task BoxesHoldTheirOutfitAndFizzle()
    {
        var coords = SEntMan.GetCoordinates(PlayerCoords);
        EntityUid chicken = default;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var boxes = ProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.Components.ContainsKey("VgSmartBox"))
                .ToList();
            Assert.That(boxes, Has.Count.GreaterThan(40));
            foreach (var proto in boxes)
            {
                var box = SEntMan.SpawnEntity(proto.ID, coords);
                var wanted = ((Content.Shared.Storage.Components.StorageFillComponent)
                    proto.Components["StorageFill"].Component).Contents.Count;
                var held = containers.GetContainer(box, StorageComponent.ContainerId).ContainedEntities;
                Assert.That(held, Has.Count.EqualTo(wanted), proto.ID);
                Assert.That(held.All(e => SEntMan.HasComponent<ClothingComponent>(e)
                                          || SEntMan.HasComponent<Content.Shared.Item.ItemComponent>(e)), proto.ID);
                if (proto.ID == "VgClothingBoxChickensuit")
                    chicken = box;
                else
                    SEntMan.DeleteEntity(box);
            }
        });

        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var storage = containers.GetContainer(chicken, StorageComponent.ContainerId);
            containers.Remove(storage.ContainedEntities[0], storage);
        });
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(chicken), Is.False, "one piece still inside");
        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var storage = containers.GetContainer(chicken, StorageComponent.ContainerId);
            containers.Remove(storage.ContainedEntities[0], storage);
        });
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(chicken), "the emptied smart-box fizzled away");
    }
}
