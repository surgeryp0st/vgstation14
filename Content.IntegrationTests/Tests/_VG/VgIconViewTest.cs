using Content.Client._VG.Chat;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>Chat icons crop a sprite to its visible pixels, so a small pill fills its icon.</summary>
[TestFixture]
[TestOf(typeof(VgIconView))]
public sealed class VgIconViewTest
{
    [Test]
    public async Task CropsToVisiblePixels()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        await client.WaitAssertion(() =>
        {
            var entMan = client.EntMan;
            var pill = entMan.SpawnEntity("Pill", MapCoordinates.Nullspace);
            var view = new VgIconView(entMan, client.ResolveDependency<IResourceManager>());
            var bounds = view.VisibleBounds(entMan.GetComponent<SpriteComponent>(pill));
            Assert.That(bounds, Is.Not.Null);
            Assert.That(bounds!.Value.Width, Is.LessThan(32));
            Assert.That(bounds.Value.Height, Is.LessThan(32));
            Assert.That(bounds.Value.Width, Is.GreaterThan(0));
            entMan.DeleteEntity(pill);
        });

        await pair.CleanReturnAsync();
    }
}
