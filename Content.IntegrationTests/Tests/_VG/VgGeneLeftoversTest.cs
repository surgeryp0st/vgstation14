using Content.Server._VG.Chat;
using Content.Shared._VG.Genetics;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Status;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Examine;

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

    [Test]
    public async Task StrongSuperFartAndMidget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = 0; x <= 4; x++)
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            // vg13 MUSTTWOHAND: M_STRONG takes it in one hand.
            var weakling = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var beacon = entMan.SpawnEntity("PlushieRatvar", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            hands.TryPickupAnyHand(weakling, entMan.SpawnEntity("Crowbar", map.GridCoords));
            Assert.That(hands.TryPickupAnyHand(weakling, beacon), Is.False, "needs both hands");
            var strong = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.GetComponent<VgDnaComponent>(strong).Mutations.Add(VgMutations.Strong);
            hands.TryPickupAnyHand(strong, entMan.SpawnEntity("Crowbar", map.GridCoords));
            Assert.That(hands.TryPickupAnyHand(strong, beacon), "one hand will do");

            // vg13 M_SUPER_FART: everyone around knocked down and stunned.
            var farter = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var bystander = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            entMan.System<VgFartSystem>().SuperFart(farter);
            Assert.That(entMan.HasComponent<Content.Shared.Stunnable.StunnedComponent>(bystander), "sent flying");
            Assert.That(entMan.HasComponent<Content.Shared.Stunnable.StunnedComponent>(farter), Is.False);

            // vg13 M_DWARF: PASSTABLE.
            var midget = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.SpawnEntity("Table", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            var movement = entMan.System<VgTileMovementSystem>();
            Assert.That(movement.Blocker(midget, map.Grid, new Vector2i(0, 0), new Vector2i(1, 0)), Is.Not.Null, "tables hold people back");
            var dna = entMan.GetComponent<VgDnaComponent>(midget);
            dna.Mutations.Add(VgMutations.Dwarf);
            Assert.That(movement.Blocker(midget, map.Grid, new Vector2i(0, 0), new Vector2i(1, 0)), Is.Null, "but not a midget");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WackySpeaksInComicSans()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.GetComponent<VgDnaComponent>(human).Mutations.Add(VgMutations.Sans);
            var ev = new Content.Shared._VG.Chat.VgSpeechClassesEvent();
            entMan.EventBus.RaiseLocalEvent(human, ref ev);
            Assert.That(ev.Classes, Does.Contain("sans"));

            var plain = Content.Shared._VG.Chat.VgChatFormat.Wrap("vg-chat-say-wrap", ("entityName", "Bob"), ("verb", "says"), ("message", "hi"));
            var wacky = Content.Shared._VG.Chat.VgChatFormat.WrapSpeech("vg-chat-say-wrap", ev.Classes, ("entityName", "Bob"), ("verb", "says"), ("message", "hi"));
            Assert.That(wacky, Is.Not.EqualTo(plain));
            Assert.That(wacky, Does.Contain("sans"));
        });

        await pair.CleanReturnAsync();
    }
}
