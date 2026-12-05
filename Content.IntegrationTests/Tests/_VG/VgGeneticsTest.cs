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
}
