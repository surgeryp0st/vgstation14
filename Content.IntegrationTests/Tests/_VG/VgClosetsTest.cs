#nullable enable
using Content.Client.Lock.Visualizers;
using Content.Client.Storage.Visualizers;
using Content.Shared.Lock;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using System;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     Generated vg13 closets (Tools/_VG/closets/gen_closets.py): filled with what vg13's atoms_to_spawn() gives, drawn
///     with vg13's closed/open icons, and secure ones locked with vg13's locked icon over them.
/// </summary>
[TestFixture]
public sealed class VgClosetsTest
{
    [Test]
    public async Task FilledAndDrawnAsVg13()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid emergency = default, locker = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -2; x <= 4; x++)
            for (var y = -2; y <= 2; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            emergency = entMan.SpawnEntity("VgClosetEmcloset", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            locker = entMan.SpawnEntity("VgSecureClosetSecurity", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            // Every vg13 emergency kit has at least three things in it.
            var stored = containers.GetContainer(emergency, "entity_storage").ContainedEntities.Count;
            Assert.That(stored, Is.GreaterThanOrEqualTo(3));
            Assert.That(containers.GetContainer(locker, "entity_storage").ContainedEntities, Is.Not.Empty);
            Assert.That(entMan.GetComponent<LockComponent>(locker).Locked, Is.True);
        });

        string State(EntityUid uid, Enum key)
        {
            var cUid = pair.ToClientUid(uid);
            var sprites = pair.Client.EntMan.System<SpriteSystem>();
            var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(cUid);
            sprites.LayerMapTryGet((cUid, sprite), key, out var index, false);
            var layer = sprite[index];
            return layer.Visible ? layer.RsiState.Name ?? "" : "";
        }

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(State(emergency, StorageVisualLayers.Base), Is.EqualTo("emergency"));
            Assert.That(State(locker, LockVisualLayers.Lock), Is.EqualTo("sec1"));
        });

        await server.WaitPost(() => entMan.System<SharedEntityStorageSystem>().OpenStorage(emergency));
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
            Assert.That(State(emergency, StorageVisualLayers.Base), Is.EqualTo("emergencyopen")));

        await pair.CleanReturnAsync();
    }
}
