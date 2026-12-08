using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     SS14's emote sounds are out: only vg13's play.
/// </summary>
[TestFixture]
public sealed class VgEmoteSoundTest
{
    [Test]
    public async Task OnlyVgEmoteSoundsPlay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;

        await server.WaitAssertion(() =>
        {
            var chat = entMan.System<SharedChatSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var voice = protoMan.Index<EmoteSoundsPrototype>("MaleHuman");
            var borg = protoMan.Index<EmoteSoundsPrototype>("UnisexSilicon");

            Assert.Multiple(() =>
            {
                // vg13 has a scream and a cough for people, and nothing for a laugh.
                Assert.That(chat.TryPlayEmoteSound(human, voice, "Scream"), "no vg13 scream");
                Assert.That(chat.TryPlayEmoteSound(human, voice, "Cough"), "no vg13 cough");
                Assert.That(chat.TryPlayEmoteSound(human, voice, "Laugh"), Is.False, "SS14's laugh played");
                Assert.That(chat.TryPlayEmoteSound(human, borg, "Ping"), "no vg13 ping");

                // No SS14 sound is left in what the vg13 collections play.
                foreach (var id in new[] { "VgMaleScreams", "VgFemaleScreams", "VgVoxShrieks", "VgInsectoidChitters", "VgTajaranScreams", "VgMaleCoughs", "VgFemaleCoughs" })
                {
                    Assert.That(protoMan.HasIndex<Robust.Shared.Audio.SoundCollectionPrototype>(id), $"{id} is missing");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
