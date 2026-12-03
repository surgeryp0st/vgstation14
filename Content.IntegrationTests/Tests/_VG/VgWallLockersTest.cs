#nullable enable
using System.Linq;
using Content.Shared.Cabinet;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 wall lockers (walllocker.dm) and potted plants (flora.dm): the emergency locker hands out three sets of
///     supplies, the defibrillator locker holds a defibrillator and is drawn open once it's taken, and the random potted
///     plant becomes one of vg13's 26.
/// </summary>
[TestFixture]
public sealed class VgWallLockersTest
{
    [Test]
    public async Task WallLockersAndPlants()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid emergency = default, defib = default, user = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -2; x <= 6; x++)
            for (var y = -2; y <= 2; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            emergency = entMan.SpawnEntity("VgEmergencyLocker", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            defib = entMan.SpawnEntity("VgDefibLocker", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            entMan.SpawnEntity("VgPottedPlantRandom", new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(10);

        int Count(string proto)
        {
            return entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == proto);
        }

        await server.WaitAssertion(() =>
        {
            // vg13: three sets, then "It's empty."
            for (var i = 0; i < 4; i++)
            {
                var ev = new InteractHandEvent(user, emergency);
                entMan.EventBus.RaiseLocalEvent(emergency, ev);
                Assert.That(ev.Handled, Is.True);
            }
            Assert.That(Count("EmergencyOxygenTankFilled"), Is.EqualTo(3));
            Assert.That(Count("ClothingMaskBreath"), Is.EqualTo(3));
            Assert.That(Count("Crowbar"), Is.EqualTo(3));

            var plants = entMan.EntityQuery<MetaDataComponent>()
                .Where(m => m.EntityPrototype?.ID.StartsWith("VgPottedPlant") == true).ToList();
            Assert.That(plants, Has.Count.EqualTo(1));
            Assert.That(plants[0].EntityPrototype!.ID, Is.Not.EqualTo("VgPottedPlantRandom"));
        });

        string State(EntityUid uid)
        {
            var cUid = pair.ToClientUid(uid);
            var sprites = pair.Client.EntMan.System<SpriteSystem>();
            var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(cUid);
            sprites.LayerMapTryGet((cUid, sprite), ItemCabinetVisuals.Layer, out var index, false);
            return sprite[index].RsiState.Name ?? "";
        }

        await pair.Client.WaitAssertion(() => Assert.That(State(defib), Is.EqualTo("medical_wall")));

        await server.WaitAssertion(() =>
        {
            var cabinet = entMan.GetComponent<ItemCabinetComponent>(defib);
            Assert.That(entMan.System<ItemCabinetSystem>().TryGetSlot((defib, cabinet), out var slot), Is.True);
            Assert.That(entMan.GetComponent<MetaDataComponent>(slot!.Item!.Value).EntityPrototype!.ID,
                Is.EqualTo("VgDefibrillator"));
            // Always open, as vg13's: the defibrillator comes straight out.
            Assert.That(entMan.System<ItemSlotsSystem>().TryEject(defib, slot, user, out _), Is.True);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(State(defib), Is.EqualTo("medical_wall_open")));

        await pair.CleanReturnAsync();
    }
}
