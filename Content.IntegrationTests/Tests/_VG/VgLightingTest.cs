#nullable enable
using Content.Server._VG.Light;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's lighting: every light that wasn't given a falloff of its own gets the one that follows vg13's straight
///     line, with vg13's range and power on vg13's fixtures.
/// </summary>
[TestFixture]
public sealed class VgLightingTest
{
    [Test]
    public async Task LightsFallOffAsInVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var fixture = entMan.SpawnEntity("VgLightFixture", map.GridCoords);
            var light = entMan.GetComponent<PointLightComponent>(fixture);
            Assert.That(light.Falloff, Is.EqualTo(VgLightingSystem.Falloff));
            Assert.That(light.CurveFactor, Is.Zero);

            // SS14's lights too.
            var lantern = entMan.SpawnEntity("FlashlightLantern", map.GridCoords);
            Assert.That(entMan.GetComponent<PointLightComponent>(lantern).Falloff, Is.EqualTo(VgLightingSystem.Falloff));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The engine's curve with that falloff stays close to vg13's 1 - distance / range.</summary>
    [Test]
    public void CurveFollowsVg13()
    {
        for (var s = 0f; s <= 1f; s += 0.05f)
        {
            var engine = (1 - s * s) * (1 - s * s) / (1 + VgLightingSystem.Falloff * s);
            Assert.That(engine, Is.EqualTo(1 - s).Within(0.09f), $"at {s:0.00} of the range");
        }
    }
}
