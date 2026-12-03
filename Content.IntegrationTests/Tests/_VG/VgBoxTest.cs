#nullable enable
using System.Collections.Generic;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Light.Components;
using Content.Server.Power.Components;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Power.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's Box, the port's main map: the station runs on the rigged debug generators without the engine.
/// </summary>
[TestFixture]
public sealed class VgBoxTest
{
    [Test]
    public async Task BoxIsPowered()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);
        });

        // Power ramps up over a few seconds.
        await pair.RunTicksSync(30 * 10);

        await server.WaitAssertion(() =>
        {
            var lights = 0;
            var lit = 0;
            var query = entMan.EntityQueryEnumerator<PoweredLightComponent, ApcPowerReceiverComponent>();
            while (query.MoveNext(out _, out _, out var receiver))
            {
                lights++;
                if (receiver.Powered)
                    lit++;
            }

            TestContext.Out.WriteLine($"{lit} of {lights} lights powered");
            Assert.That(lights, Is.GreaterThan(100));
            Assert.That(lit, Is.GreaterThanOrEqualTo(lights * 0.8), $"only {lit} of {lights} lights are powered");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13's airless turfs (the shuttles' engine bays, outside catwalks) start as vacuum, and the tiles under
    ///     objects that stand on space are space; the arrivals shuttle's cabin has air.
    /// </summary>
    [Test]
    public async Task AirlessTilesAreVacuum()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);
        });

        await pair.RunTicksSync(30 * 3);

        await server.WaitAssertion(() =>
        {
            var atmos = entMan.System<AtmosphereSystem>();
            var xforms = entMan.System<SharedTransformSystem>();

            float Moles(EntityUid uid)
            {
                var xform = entMan.GetComponent<TransformComponent>(uid);
                var tile = entMan.System<SharedMapSystem>().TileIndicesFor(xform.GridUid!.Value,
                    entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(xform.GridUid!.Value),
                    xform.Coordinates);
                return atmos.GetTileMixture(xform.GridUid, xform.MapUid, tile)?.TotalMoles ?? 0f;
            }

            var heaters = 0;
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            var cabin = new List<float>();
            while (query.MoveNext(out var uid, out var meta))
            {
                switch (meta.EntityPrototype?.ID)
                {
                    case "VgShuttleEngineHeater":
                        heaters++;
                        Assert.That(Moles(uid), Is.LessThan(1f), $"{entMan.ToPrettyString(uid)} has air");
                        break;
                    case "SpawnPointLatejoin":
                        cabin.Add(Moles(uid));
                        break;
                }
            }

            Assert.That(heaters, Is.GreaterThan(0));
            Assert.That(cabin, Is.Not.Empty);
            Assert.That(cabin, Has.All.GreaterThan(50f), "the arrivals shuttle's cabin has air");
        });

        await pair.CleanReturnAsync();
    }
}
