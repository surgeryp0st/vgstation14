#nullable enable
using Content.Shared._VG.Storage;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 storage (storage.dm can_be_inserted()): what fits goes by vg13 item sizes, the biggest size a container takes,
///     the total and the slots, not SS14's grid.
/// </summary>
[TestFixture]
public sealed class VgStorageTest
{
    /// <summary>Puts copies of an item in until one doesn't go in; how many went in.</summary>
    private static int Fill(IEntityManager entMan, SharedStorageSystem storage, EntityUid container, string item, int max = 60)
    {
        for (var i = 0; i < max; i++)
        {
            var thing = entMan.SpawnEntity(item, entMan.GetComponent<TransformComponent>(container).Coordinates);
            if (!storage.CanInsert(container, thing, out _) || !storage.Insert(container, thing, out _, playSound: false))
            {
                entMan.DeleteEntity(thing);
                return i;
            }
        }
        return max;
    }

    [Test]
    public async Task Vg13SizesTotalsAndSlots()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var storage = entMan.System<SharedStorageSystem>();
            var vg = entMan.System<VgStorageSystem>();
            Assert.That(vg.Enabled);

            int Size(string id)
            {
                var probe = entMan.SpawnEntity(id, map.GridCoords);
                var size = VgStorageSystem.WClass(entMan.GetComponent<ItemComponent>(probe));
                entMan.DeleteEntity(probe);
                return size;
            }

            var binoculars = Size("Binoculars");
            var crowbar = Size("Crowbar");
            var screwdriver = Size("Screwdriver");
            Assert.That(binoculars, Is.EqualTo(VgStorageSystem.Medium));
            Assert.That(crowbar, Is.EqualTo(VgStorageSystem.Small), "a crowbar is small, as in vg13");
            Assert.That(screwdriver, Is.LessThanOrEqualTo(VgStorageSystem.Small));

            // A backpack takes medium things, 21 in all: seven binoculars, or ten crowbars.
            var backpack = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            Assert.That(Fill(entMan, storage, backpack, "Binoculars"), Is.EqualTo(21 / binoculars));
            var backpack2 = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            Assert.That(Fill(entMan, storage, backpack2, "Crowbar"), Is.EqualTo(21 / crowbar));

            // A box takes small things only, 14 in all.
            var box = entMan.SpawnEntity("BoxCardboard", map.GridCoords);
            entMan.System<SharedContainerSystem>().CleanContainer(entMan.GetComponent<StorageComponent>(box).Container);
            Assert.That(Fill(entMan, storage, box, "Binoculars"), Is.EqualTo(0));
            Assert.That(Fill(entMan, storage, box, "Crowbar"), Is.EqualTo(14 / crowbar));

            // A utility belt has 14 slots, whatever the sizes add up to.
            var belt = entMan.SpawnEntity("ClothingBeltUtility", map.GridCoords);
            entMan.System<SharedContainerSystem>().CleanContainer(entMan.GetComponent<StorageComponent>(belt).Container);
            Assert.That(Fill(entMan, storage, belt, "Screwdriver"), Is.EqualTo(14));

            // A backpack doesn't go in a backpack.
            var other = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            var empty = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            Assert.That(storage.CanInsert(empty, other, out _), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
