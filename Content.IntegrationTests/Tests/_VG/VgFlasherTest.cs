#nullable enable
using Content.Server._VG.Security;
using Content.Shared.Power.EntitySystems;
using Content.Shared._VG.Security;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 mounted flasher (flasher.dm): setting off its id_tag floors and stuns whoever sees it within two tiles, then
///     it waits fifteen seconds; a disconnected bulb doesn't flash.
/// </summary>
[TestFixture]
public sealed class VgFlasherTest
{
    [Test]
    public async Task FlashesItsCell()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid flasher = default, near = default, far = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 6; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            flasher = entMan.SpawnEntity("VgFlasher", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(flasher, false);
            entMan.GetComponent<VgFlasherComponent>(flasher).IdTag = "Cell 1";
            near = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            far = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 5.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<VgFlasherSystem>();
            system.FlashTag("Cell 2");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(near), Is.False, "another cell's tag");

            system.FlashTag("Cell 1");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(near), Is.True);
            Assert.That(entMan.HasComponent<KnockedDownComponent>(far), Is.False, "out of range");

            // Fifteen seconds between flashes.
            Assert.That(system.Flash((flasher, entMan.GetComponent<VgFlasherComponent>(flasher))), Is.False);
        });

        await pair.RunSeconds(16);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgFlasherComponent>(flasher);
            comp.Disabled = true;
            Assert.That(entMan.System<VgFlasherSystem>().Flash((flasher, comp)), Is.False, "bulb disconnected");
            comp.Disabled = false;
            Assert.That(entMan.System<VgFlasherSystem>().Flash((flasher, comp)), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
