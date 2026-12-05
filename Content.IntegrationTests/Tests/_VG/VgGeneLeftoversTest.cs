using Content.Server._VG.Chat;
using Content.Shared._VG.Genetics;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's gene overlays and the fart emote with toxic farts.</summary>
[TestFixture]
public sealed class VgGeneLeftoversTest
{
    [Test]
    public async Task GeneOverlays()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid human = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(human);
            dna.Mutations.Add(VgMutations.ResistHeat);
            dna.Mutations.Add(VgMutations.ResistCold);
            dna.Mutations.Add(VgMutations.Horns);
            entMan.Dirty(human, dna);
        });
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var clientEnt = pair.Client.EntMan;
            var uid = pair.ToClientUid(human);
            var sprites = clientEnt.System<SpriteSystem>();
            var sprite = clientEnt.GetComponent<SpriteComponent>(uid);
            bool Shown(string state) => sprites.LayerMapTryGet((uid, sprite), "vg_gene_" + state, out var i, false) && sprite[i].Visible;

            Assert.That(Shown("coldfire_s"), "both resistances are one coldfire aura");
            Assert.That(Shown("cold_s") || Shown("fire_s"), Is.False);
            Assert.That(Shown("horns_s"));
            Assert.That(Shown("telekinesishead_s"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FartsAndToxicFarts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var chat = entMan.System<SharedChatSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(chat.TryEmoteWithChat(human, VgFartSystem.Emote), "farts");
            Assert.That(chat.TryEmoteWithChat(human, VgFartSystem.Emote), Is.False, "strains, and nothing happens");

            // Toxic farts in a suit, no internals: you gas yourself.
            var farter = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.GetComponent<VgDnaComponent>(farter).Mutations.Add(VgMutations.ToxicFarts);
            var suit = entMan.SpawnEntity("ClothingOuterArmorBasic", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(farter, suit, "outerClothing", true, true));
            Assert.That(chat.TryEmoteWithChat(farter, VgFartSystem.Emote));
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(farter, "bloodstream", out _, out var chemicals));
            Assert.That(chemicals!.GetTotalPrototypeQuantity("SpaceDrugs").Float(), Is.InRange(10f, 50f));
        });

        await pair.CleanReturnAsync();
    }
}
