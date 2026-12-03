#nullable enable
using Content.Shared._VG.Decor;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 paintings (paintings.dm): a random painting picks one of vg13's available paintings, which names it.
/// </summary>
[TestFixture]
public sealed class VgPaintingTest
{
    [Test]
    public async Task RandomPaintingIsNamed()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid painting = default, blank = default;
        await server.WaitPost(() =>
        {
            painting = entMan.SpawnEntity("VgPaintingRandom", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            blank = entMan.SpawnEntity("VgPainting", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var paint = entMan.GetComponent<VgPaintingComponent>(painting).Paint;
            Assert.That(VgPaintingComponent.Available, Does.Contain(paint));
            Assert.That(entMan.GetComponent<MetaDataComponent>(painting).EntityName, Is.Not.EqualTo("painting"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(painting).EntityName, Does.Not.StartWith("vg-painting"));

            Assert.That(entMan.GetComponent<MetaDataComponent>(blank).EntityName, Is.EqualTo("painting"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(blank).EntityDescription,
                Is.EqualTo("So perfectly blank you dare not paint on it."));
        });

        await pair.CleanReturnAsync();
    }
}
