#nullable enable
using Content.Shared._VG.Machines;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 shower (watercloset.dm): turning it on scrubs whoever stands under it, and while it runs it eases their body
///     temperature toward 37.5 C by a degree each machinery tick.
/// </summary>
[TestFixture]
public sealed class VgShowerTest
{
    [Test]
    public async Task WashesAndWarms()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid shower = default, human = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            shower = entMan.SpawnEntity("VgShower", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        const float start = 300f;
        await server.WaitAssertion(() =>
        {
            var forensics = entMan.EnsureComponent<ForensicsComponent>(human);
            forensics.Fingerprints.Add("a print");
            forensics.Fibers.Add("a fiber");
            entMan.System<SharedTemperatureSystem>().VgSetTemperature(human, start);

            var ev = new InteractHandEvent(human, shower);
            entMan.EventBus.RaiseLocalEvent(shower, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<VgShowerComponent>(shower).On, Is.True);
            Assert.That(forensics.Fingerprints, Is.Empty);
            Assert.That(forensics.Fibers, Is.Empty);
        });

        // A few machinery ticks (2 s each): warmer, but no more than a degree a tick plus the body's own drift.
        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            var temp = entMan.GetComponent<TemperatureComponent>(human).Temperature;
            Assert.That(temp, Is.GreaterThan(start + 1f));
        });

        await pair.CleanReturnAsync();
    }
}
