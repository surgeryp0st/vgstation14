#nullable enable
using System.Linq;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>SS14 item ids that are vg13's items now.</summary>
[TestFixture]
public sealed class VgItemAliasTest
{
    [Test]
    public async Task DonutBoxIsVg13s()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var box = entMan.SpawnEntity("FoodBoxDonut", map.GridCoords);
            var storage = entMan.GetComponent<StorageComponent>(box);
            var inside = storage.Container.ContainedEntities.Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID).ToList();
            Assert.That(inside, Has.Count.EqualTo(6));
            Assert.That(inside, Is.All.EqualTo("VgFoodDonutNormal"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(box).EntityPrototype!.Parents, Does.Contain("VgFoodBoxDonut"));

            var goggles = entMan.SpawnEntity("ClothingEyesGlassesChemical", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(goggles).EntityName, Is.EqualTo("science goggles"));
        });

        await pair.CleanReturnAsync();
    }
}
