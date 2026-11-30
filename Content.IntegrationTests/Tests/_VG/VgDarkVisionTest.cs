#nullable enable
using System.Linq;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 dark vision: Tajaran eyes light up the dark for their own player, and only while they work.</summary>
[TestFixture]
public sealed class VgDarkVisionTest
{
    [Test]
    public async Task TajaranSeesInTheDark()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var sEntMan = server.EntMan;
        EntityUid tajaran = default;

        float Ambient() => client.EntMan.GetComponentOrNull<MapLightComponent>(client.EntMan.GetEntity(sEntMan.GetNetEntity(map.MapUid)))?.AmbientLightColor.R ?? 0;

        await server.WaitPost(() =>
        {
            tajaran = sEntMan.SpawnEntity("MobTajaran", map.GridCoords);
            var minds = sEntMan.System<SharedMindSystem>();
            var session = server.PlayerMan.Sessions.First();
            minds.TransferTo(minds.GetOrCreateMind(session.UserId), tajaran);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() => Assert.That(Ambient(), Is.GreaterThan(0.2f), "vg13 tajaran dark plane, 155"));

        // Broken eyes see nothing in the dark either.
        await server.WaitPost(() =>
        {
            var body = sEntMan.GetComponent<Content.Shared._VG.Body.VgBodyComponent>(tajaran);
            body.Organs[Content.Shared._VG.Body.VgOrgans.Eyes].Damage = 100;
            sEntMan.Dirty(tajaran, body);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() => Assert.That(Ambient(), Is.EqualTo(0).Within(0.001f)));

        await pair.CleanReturnAsync();
    }
}
