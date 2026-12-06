#nullable enable
using Content.Shared._VG.Body;
using Content.Shared._VG.Cosmetics;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 makeup (cosmetics.dm): a human does their own lips and eyes; old lipstick has to be wiped off (with paper,
///     aimed at the mouth) before more goes on; the random lipstick is named after its colour.
/// </summary>
[TestFixture]
public sealed class VgMakeupTest
{
    [Test]
    public async Task ApplyAndWipe()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgMakeupSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var lipstick = entMan.SpawnEntity("VgLipstickJade", map.GridCoords);
            var shadow = entMan.SpawnEntity("VgEyeshadowPurple", map.GridCoords);
            var random = entMan.SpawnEntity("VgLipstickRandom", map.GridCoords);
            var paper = entMan.SpawnEntity("Paper", map.GridCoords);

            var lip = entMan.GetComponent<VgCosmeticComponent>(lipstick);
            Assert.That(sys.TryApply((lipstick, lip), human, human), Is.True);
            Assert.That(sys.TryApply((shadow, entMan.GetComponent<VgCosmeticComponent>(shadow)), human, human), Is.True);
            var makeup = entMan.GetComponent<VgMakeupComponent>(human);
            Assert.That(makeup.Lips, Is.EqualTo("jade"));
            Assert.That(makeup.Eyes, Is.EqualTo("purple"));
            Assert.That(sys.TryApply((lipstick, lip), human, human), Is.False, "old lipstick must be wiped first");

            sys.TryWipe(paper, human, human, VgLimbs.Mouth);
            Assert.That(makeup.Lips, Is.Null);
            Assert.That(makeup.Eyes, Is.EqualTo("purple"));

            var randomColour = entMan.GetComponent<VgCosmeticComponent>(random).Colour;
            Assert.That(entMan.GetComponent<MetaDataComponent>(random).EntityName, Is.EqualTo($"{randomColour} lipstick"));

            foreach (var uid in new[] { human, lipstick, shadow, random, paper })
                entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
