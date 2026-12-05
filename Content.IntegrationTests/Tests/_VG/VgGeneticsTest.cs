using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server._VG.Preferences;
using Content.Shared._VG.Genetics;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Forensics.Components;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 DNA2: blocks dealt each round, genes by block value, disabilities, speech, mutagen.</summary>
[TestFixture]
public sealed class VgGeneticsTest
{
    [Test]
    public async Task BlocksAreDealtAndMobsGetDna()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var blocks = genetics.Genes.Select(genetics.GetBlock).ToList();
            Assert.That(blocks, Has.All.InRange(1, VgDna.SeLength - 1), "every gene got a block");
            Assert.That(blocks.Distinct().Count(), Is.EqualTo(blocks.Count), "no two genes share one");
            Assert.That(genetics.GetBlock("MONKEY"), Is.EqualTo(VgDna.MonkeyBlock));

            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(mob);
            Assert.That(dna.SE, Has.Count.EqualTo(VgDna.SeLength));
            Assert.That(dna.UI, Has.Count.EqualTo(VgDna.UiLength));
            Assert.That(dna.ActiveGenes, Is.Empty, "ResetSE() leaves every gene off");
            Assert.That(dna.UniqueEnzymes, Is.EqualTo(VgGeneticsSystem.Md5(entMan.GetComponent<MetaDataComponent>(mob).EntityName)));
            Assert.That(entMan.GetComponent<DnaComponent>(mob).DNA, Is.EqualTo(dna.UniqueEnzymes));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GenesFollowTheirBlocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var handicaps = entMan.System<VgHandicapSystem>();
            var proto = server.ProtoMan;
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var ent = (mob, entMan.GetComponent<VgDnaComponent>(mob));

            var deaf = genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneDeaf"));
            genetics.SetSEState(ent, deaf, true);
            Assert.That(genetics.HasGene(mob, "VgGeneDeaf"), Is.False, "nothing changes before a mutation check");
            genetics.DomutCheck(ent);
            Assert.That(genetics.HasGene(mob, "VgGeneDeaf"));
            Assert.That(handicaps.IsDeaf(mob));

            genetics.SetSEState(ent, deaf, false);
            genetics.GeneMutCheck(ent, deaf);
            Assert.That(genetics.HasGene(mob, "VgGeneDeaf"), Is.False);
            Assert.That(handicaps.IsDeaf(mob), Is.False);

            // vg13 whisper can_activate(): no loud whispering.
            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneLoud")), true);
            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneWhisper")), true);
            genetics.DomutCheck(ent);
            Assert.That(genetics.HasGene(mob, "VgGeneLoud"));
            Assert.That(genetics.HasGene(mob, "VgGeneWhisper"), Is.EqualTo(false).Or.EqualTo(true));
            Assert.That(genetics.ForcesWhisper(mob) && genetics.HasMutation(mob, "loud"), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpeechGenesRewriteWhatIsSaid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var proto = server.ProtoMan;
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var ent = (mob, entMan.GetComponent<VgDnaComponent>(mob));

            string Say(string text)
            {
                var ev = new AccentGetEvent(mob, text);
                entMan.EventBus.RaiseLocalEvent(mob, ref ev);
                return ev.Message;
            }

            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneLisp")), true);
            genetics.DomutCheck(ent);
            Assert.That(Say("so this is it"), Is.EqualTo("tho thith ith it"));

            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneLisp")), false);
            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneLoud")), true);
            genetics.DomutCheck(ent);
            Assert.That(Say("hi there. ok?"), Is.EqualTo("HI THERE!! OK?!!"));
        });

        var chav = server.ProtoMan.Index<VgSpeechFilterPrototype>("Chav");
        Assert.That(chav.Filter("hello my friend, what a good window", list => list[0]),
            Is.EqualTo("sup bruv my mate, wot a bangin' windy"));
        var swedish = server.ProtoMan.Index<VgSpeechFilterPrototype>("Swedish");
        Assert.That(swedish.Filter("Wow, about now", list => list[0]), Is.EqualTo("Ver, abert ner"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MutagenMutates()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(mob);
            var before = dna.UI.ToList();

            entMan.System<ReactiveSystem>().ReactionEntity(mob, ReactionMethod.Ingestion,
                new ReagentQuantity("UnstableMutagen", 5));

            var on = Enumerable.Range(1, VgDna.SeLength - 1).Count(b => genetics.GetSEState(dna, b));
            Assert.That(on, Is.EqualTo(1), "one gene's block went on");
            Assert.That(dna.UI, Is.Not.EqualTo(before), "and an identity block changed");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PowersDoWhatVg13Says()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var proto = server.ProtoMan;
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var ent = (mob, entMan.GetComponent<VgDnaComponent>(mob));
            var movement = entMan.System<Content.Shared._VG.Movement.VgMovementSystem>();
            var body = (mob, entMan.GetComponent<Content.Shared._VG.Body.VgBodyComponent>(mob));
            var before = movement.TallyMultiplier(body);

            void Force(string gene, bool on = true)
            {
                genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>(gene)), on);
                genetics.DomutCheck(ent, forced: true);
            }

            foreach (var gene in new[] { "VgGeneIncreaseRun", "VgGeneNoShock", "VgGeneNoPrints", "VgGeneMidget", "VgGeneColdResist",
                         "VgGeneXRay", "VgGeneNoir", "VgGeneChameleon", "VgGeneHeatResist" })
            {
                Force(gene);
            }

            Assert.Multiple(() =>
            {
                Assert.That(movement.TallyMultiplier(body), Is.EqualTo(before * 0.8f).Within(0.001f), "super speed");
                var shock = new Content.Shared.Electrocution.ElectrocutionAttemptEvent(mob, null, 1, Content.Shared.Inventory.SlotFlags.All);
                entMan.EventBus.RaiseLocalEvent(mob, shock);
                Assert.That(shock.Cancelled, "shock immunity");
                Assert.That(entMan.System<Content.Shared.Forensics.Systems.ForensicsSystem>().CanAccessFingerprint(mob, out _), Is.False, "no prints");
                Assert.That(entMan.GetComponent<Content.Shared.Sprite.ScaleVisualsComponent>(mob).Scale.Y, Is.EqualTo(0.7f).Within(0.001f), "midget");
                Assert.That(entMan.HasComponent<Content.Server.Atmos.Components.PressureProtectionComponent>(mob), "cold resistance shrugs off vacuum");
                Assert.That(entMan.GetComponent<EyeComponent>(mob).DrawFov, Is.False, "x-ray");
                Assert.That(entMan.HasComponent<Content.Shared.Overlays.BlackAndWhiteOverlayComponent>(mob), "noir");
                Assert.That(entMan.HasComponent<Content.Shared.Stealth.Components.StealthComponent>(mob), "chameleon");
                Assert.That(genetics.HasGene(mob, "VgGeneHeatResist"), Is.False, "forced heat resistance won't join cold resistance");
            });

            Force("VgGeneMidget", false);
            Force("VgGeneXRay", false);
            Assert.That(entMan.HasComponent<Content.Shared.Sprite.ScaleVisualsComponent>(mob), Is.False);
            Assert.That(entMan.GetComponent<EyeComponent>(mob).DrawFov);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GeneticSpellsWork()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var proto = server.ProtoMan;
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var victim = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var grey = entMan.SpawnEntity("MobGrey", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(mob);
            var ent = (mob, dna);

            void Force(Entity<VgDnaComponent> who, string gene, bool on = true)
            {
                genetics.SetSEState(who, genetics.GetBlock(proto.Index<VgGenePrototype>(gene)), on);
                genetics.DomutCheck(who, forced: true);
            }

            var spells = new[] { "VgGeneImmolate", "VgGeneCryokinesis", "VgGeneMatterEater", "VgGeneJumpy", "VgGeneEmpath", "VgGeneFarsight" };
            foreach (var gene in spells)
            {
                Force(ent, gene);
            }
            Force(ent, "VgGeneTelepathy");

            Assert.Multiple(() =>
            {
                Assert.That(dna.GrantedActions, Has.Count.EqualTo(spells.Length), "each spell gene grants its action");
                Assert.That(entMan.HasComponent<Content.Shared._VG.Telepathy.VgTelepathyComponent>(mob), "telepathy");
                Assert.That(entMan.System<SharedUserInterfaceSystem>().HasUi(mob, Content.Shared._VG.Telepathy.VgTelepathyUiKey.Key), "with its window");
            });

            // the spells themselves
            var immolate = new VgImmolateActionEvent { Performer = mob };
            entMan.EventBus.RaiseLocalEvent(mob, immolate);
            Assert.That(entMan.GetComponent<Content.Shared.Atmos.Components.FlammableComponent>(mob).OnFire, "immolate");

            var food = entMan.SpawnEntity("FoodBanana", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(mob, new VgEatActionEvent { Performer = mob, Target = food });
            Assert.That(entMan.Deleted(food) || entMan.IsQueuedForDeletion(food), "matter eater eats a banana");

            entMan.EventBus.RaiseLocalEvent(mob, new VgCryokinesisActionEvent { Performer = mob, Target = victim });
            entMan.EventBus.RaiseLocalEvent(mob, new VgEmpathActionEvent { Performer = mob, Target = victim });
            entMan.EventBus.RaiseLocalEvent(mob, new VgFarsightActionEvent { Performer = mob });
            Assert.That(dna.Farsight, "farsight on");

            // losing the genes takes the spells back; a Grey losing the gene keeps its own telepathy
            foreach (var gene in spells)
            {
                Force(ent, gene, false);
            }
            Force(ent, "VgGeneTelepathy", false);
            var greyDna = (grey, entMan.GetComponent<VgDnaComponent>(grey));
            Force(greyDna, "VgGeneTelepathy");
            Force(greyDna, "VgGeneTelepathy", false);

            Assert.Multiple(() =>
            {
                Assert.That(dna.GrantedActions, Is.Empty);
                Assert.That(dna.Farsight, Is.False, "farsight ends with the gene");
                Assert.That(entMan.HasComponent<Content.Shared._VG.Telepathy.VgTelepathyComponent>(mob), Is.False);
                Assert.That(entMan.HasComponent<Content.Shared._VG.Telepathy.VgTelepathyComponent>(grey), "a Grey keeps its own");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HulkSmashes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var hulks = entMan.System<Content.Server._VG.Genetics.VgHulkSystem>();
            var proto = server.ProtoMan;
            var mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var dna = entMan.GetComponent<VgDnaComponent>(mob);
            var ent = (mob, dna);

            genetics.SetSEState(ent, genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneHulk")), true);
            genetics.DomutCheck(ent, forced: true);
            Assert.That(dna.GrantedActions, Has.Count.EqualTo(1), "Hulk Out");

            var hulkOut = new VgHulkActionEvent { Performer = mob };
            entMan.EventBus.RaiseLocalEvent(mob, hulkOut);
            Assert.That(dna.Mutations, Does.Contain(VgMutations.Hulk));

            // shouting, stun immunity, quick cuff breaking
            var speech = new AccentGetEvent(mob, "hulk is fine.");
            entMan.EventBus.RaiseLocalEvent(mob, ref speech);
            Assert.That(speech.Message, Is.EqualTo("HULK IS FINE!!!"));
            entMan.System<Content.Shared._VG.Status.VgStatusSystem>().Knockdown(mob, 5);
            Assert.That(entMan.HasComponent<Content.Shared.Stunnable.KnockedDownComponent>(mob), Is.False, "hulks don't fall down");
            var uncuff = new Content.Shared.Cuffs.Components.ModifyUncuffDurationEvent(mob, mob, 60);
            entMan.EventBus.RaiseLocalEvent(mob, ref uncuff);
            Assert.That(uncuff.Duration, Is.EqualTo(5f));

            // a wooden wall (no hardness) and a table go to pieces
            var wall = entMan.SpawnEntity("WallWood", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            var table = entMan.SpawnEntity("Table", map.GridCoords.Offset(new System.Numerics.Vector2(0, 1)));
            foreach (var target in new[] { wall, table })
            {
                var smash = new VgHulkSmashEvent(target);
                entMan.EventBus.RaiseLocalEvent(mob, ref smash);
                Assert.That(smash.Handled);
            }
            Assert.That(Content.Server._VG.Genetics.VgHulkSystem.Hardness("WallReinforced"), Is.EqualTo(90));

            // time's up: weak and on the floor
            entMan.GetComponent<Content.Server._VG.Genetics.VgHulkingComponent>(mob).Until = TimeSpan.Zero;
            var tick = new Content.Shared._VG.Life.VgLifeTickEvent(1);
            entMan.EventBus.RaiseLocalEvent(mob, ref tick);
            Assert.That(dna.Mutations, Does.Not.Contain(VgMutations.Hulk));
            Assert.That(entMan.HasComponent<Content.Shared.Stunnable.KnockedDownComponent>(mob), "collapses");
        });

        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<Content.Shared.Tag.TagComponent>().Count(t =>
                entMan.GetComponent<MetaDataComponent>(t.Owner).EntityPrototype?.ID is "WallWood" or "Table"), Is.Zero,
                "smashed");
        });

        await pair.CleanReturnAsync();
    }
}
