#nullable enable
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
}
