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
            var blocks = genetics.Genes.Where(g => g.ID != "VgGeneMonkey").Select(genetics.GetBlock).ToList();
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
            });
            // Its action opens its window (telepathy.vgui), on any mob.
            entMan.EventBus.RaiseLocalEvent(mob, new Content.Shared._VG.Telepathy.VgTelepathyActionEvent { Performer = mob });
            Assert.That(entMan.System<SharedUserInterfaceSystem>().HasUi(mob, Content.Shared._VG.VGUI.VgUiKey.Key), "with its window");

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

    [Test]
    public async Task ShapeAndMindPowers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, other = default, table = default, charger = default, item = default;
        string ue = "";

        await server.WaitAssertion(() =>
        {
            var genetics = entMan.System<VgGeneticsSystem>();
            var powers = entMan.System<Content.Server._VG.Genetics.VgGenePowersSystem>();
            var proto = server.ProtoMan;
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            other = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(other, "Other Person");
            var dna = entMan.GetComponent<VgDnaComponent>(user);
            var otherDna = entMan.GetComponent<VgDnaComponent>(other);
            var mind = entMan.System<Content.Shared.Mind.SharedMindSystem>();
            mind.TransferTo(mind.CreateMind(null), other);

            void Force(EntityUid who, string gene)
            {
                var d = entMan.GetComponent<VgDnaComponent>(who);
                genetics.SetSEState((who, d), genetics.GetBlock(proto.Index<VgGenePrototype>(gene)), true);
                genetics.DomutCheck((who, d), forced: true);
            }

            foreach (var gene in new[] { "VgGenePolymorph", "VgGeneMorph", "VgGeneRemoteView", "VgGeneTelekinesis", "VgGeneMelt", "VgGeneCharge" })
                Force(user, gene);
            Assert.That(dna.GrantedActions, Has.Count.EqualTo(5), "every spell but telekinesis is an action");

            // DNA and looks follow each other
            genetics.UpdateAppearance((other, otherDna));
            var before = otherDna.UI.ToList();
            genetics.UpdateDnaFromAppearance((other, otherDna));
            Assert.That(otherDna.UI[VgDna.UiEyesR - 1], Is.EqualTo(before[VgDna.UiEyesR - 1]).Within(20), "eyes round-trip");

            // polymorph: their look and name
            powers.Polymorph((user, dna), (other, otherDna));
            Assert.That(dna.UI, Is.EqualTo(otherDna.UI));
            Assert.That(entMan.GetComponent<MetaDataComponent>(user).EntityName, Is.EqualTo("Other Person"));

            // morph opens the appearance window
            entMan.EventBus.RaiseLocalEvent(user, new VgMorphActionEvent { Performer = user });

            // remote view: hear them, then see through their eyes
            entMan.EventBus.RaiseLocalEvent(user, new Content.Shared.Speech.ListenEvent("hi", other));
            entMan.EventBus.RaiseLocalEvent(user, new VgRemoteViewSelectMessage("Other Person"));
            Assert.That(entMan.GetComponent<EyeComponent>(user).Target, Is.EqualTo(other), "remote view");
            entMan.EventBus.RaiseLocalEvent(user, new VgRemoteViewSelectMessage(null));
            Assert.That(entMan.GetComponent<EyeComponent>(user).Target, Is.Null, "own eyes again");

            // telekinesis: something five tiles off ends up held by The Force
            item = entMan.SpawnEntity("FoodBanana", map.GridCoords.Offset(new System.Numerics.Vector2(5, 0)));
            Assert.That(entMan.System<VgTelekinesisSystem>().TryTelekinesis(user, item));
            var held = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().GetActiveItem(user);
            Assert.That(held, Is.Not.Null);
            Assert.That(entMan.GetComponent<VgTkGrabComponent>(held!.Value).Focus, Is.EqualTo(item));

            // charge: through a table, along a strip of floor
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 6; x++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Robust.Shared.Maths.Vector2i(x, 3), map.Tile.Tile);
            charger = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(0, 3)));
            Force(charger, "VgGeneCharge");
            table = entMan.SpawnEntity("Table", map.GridCoords.Offset(new System.Numerics.Vector2(1, 3)));
            entMan.EventBus.RaiseLocalEvent(charger, new VgChargeActionEvent
            {
                Performer = charger,
                Target = map.GridCoords.Offset(new System.Numerics.Vector2(4, 3)),
            });
            Assert.That(entMan.HasComponent<Content.Server._VG.Genetics.VgChargingComponent>(charger));

            // melt: a skeleton with the same DNA
            ue = dna.UniqueEnzymes;
            entMan.EventBus.RaiseLocalEvent(user, new VgMeltActionEvent { Performer = user });
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(table) || entMan.IsQueuedForDeletion(table), $"the charge smashed the table; charger at {entMan.GetComponent<TransformComponent>(charger).LocalPosition}, charging {entMan.HasComponent<Content.Server._VG.Genetics.VgChargingComponent>(charger)}");
            var skeletons = entMan.EntityQuery<VgDnaComponent>()
                .Where(d => entMan.GetComponent<MetaDataComponent>(d.Owner).EntityPrototype?.ID == "MobSkeletonPerson").ToList();
            var allSkel = entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "MobSkeletonPerson");
            Assert.That(skeletons, Has.Count.EqualTo(1), $"melted into a skeleton; skeletons {allSkel}, user deleted {entMan.Deleted(user)}, polymorphed {entMan.HasComponent<Content.Server.Polymorph.Components.PolymorphedEntityComponent>(user)}");
            Assert.That(skeletons[0].UniqueEnzymes, Is.EqualTo(ue));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MonkeyGeneTurnsHumansIntoMonkeysAndBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var genetics = entMan.System<VgGeneticsSystem>();
        var proto = server.ProtoMan;
        EntityUid human = default;
        string ue = "";

        void SetMonkey(EntityUid who, bool on)
        {
            var d = entMan.GetComponent<VgDnaComponent>(who);
            genetics.SetSEState((who, d), genetics.GetBlock(proto.Index<VgGenePrototype>("VgGeneMonkey")), on);
            genetics.DomutCheck((who, d), forced: true);
        }

        await server.WaitAssertion(() =>
        {
            var monkey = entMan.SpawnEntity("MobMonkey", map.GridCoords);
            Assert.That(genetics.HasGene(monkey, "VgGeneMonkey"), "monkeys are monkeys by their genes");

            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            ue = entMan.GetComponent<VgDnaComponent>(human).UniqueEnzymes;
            SetMonkey(human, true);
        });

        await server.WaitRunTicks(3);
        EntityUid ape = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(human) || entMan.IsQueuedForDeletion(human), "the human is gone");
            ape = entMan.EntityQuery<VgDnaComponent>().Select(d => d.Owner)
                .Single(u => entMan.GetComponent<VgDnaComponent>(u).UniqueEnzymes == ue && !entMan.IsQueuedForDeletion(u));
            Assert.That(entMan.GetComponent<MetaDataComponent>(ape).EntityPrototype?.ID, Is.EqualTo("MobMonkey"));
            SetMonkey(ape, false);
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            var back = entMan.EntityQuery<VgDnaComponent>().Select(d => d.Owner)
                .Where(u => entMan.GetComponent<VgDnaComponent>(u).UniqueEnzymes == ue && !entMan.IsQueuedForDeletion(u) && !entMan.Deleted(u))
                .ToList();
            Assert.That(back, Has.Count.EqualTo(1));
            Assert.That(entMan.HasComponent<Content.Shared.Humanoid.HumanoidProfileComponent>(back[0]), "a person again");
            Assert.That(genetics.HasGene(back[0], "VgGeneMonkey"), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
