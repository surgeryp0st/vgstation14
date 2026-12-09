#nullable enable
using Content.Shared._VG.Machines;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using System;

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
            {
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
                // A sealed stall: out in space the body would freeze faster than the water warms it (vg13 space is 2.7 K).
                if (x != 0 || y != 0)
                    entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));
            }
            shower = entMan.SpawnEntity("VgShower", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            var air = entMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>()
                .GetTileMixture(map.Grid.Owner, null, Vector2i.Zero, true)!;
            air.Clear();
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, Content.Shared.Atmos.Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, Content.Shared.Atmos.Atmospherics.NitrogenMolesStandard);
            air.Temperature = Content.Shared.Atmos.Atmospherics.T20C;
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

    /// <summary>vg13 urinal: a click flushes it for ten seconds; a click while it flushes doesn't start another.</summary>
    [Test]
    public async Task UrinalFlushes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid urinal = default, user = default;
        await server.WaitPost(() =>
        {
            urinal = entMan.SpawnEntity("VgUrinal", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        TimeSpan? end = null;
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < 2; i++)
            {
                var ev = new InteractHandEvent(user, urinal);
                entMan.EventBus.RaiseLocalEvent(urinal, ev);
                Assert.That(ev.Handled, Is.True);
                end ??= entMan.GetComponent<VgUrinalComponent>(urinal).FlushEnd;
            }
            Assert.That(end, Is.Not.Null);
            Assert.That(entMan.GetComponent<VgUrinalComponent>(urinal).FlushEnd, Is.EqualTo(end));
        });

        await pair.RunSeconds(11);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<VgUrinalComponent>(urinal).FlushEnd, Is.Null));

        await pair.CleanReturnAsync();
    }
}
