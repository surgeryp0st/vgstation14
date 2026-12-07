#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Disease;
using Content.Server.GameTicking;
using Content.Shared._VG.Disease;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 diseases in the round: the pathogen HUD on science goggles and the viral infection and outbreak events.
/// </summary>
[TestFixture]
public sealed class VgDiseaseRoundTest
{
    private static readonly Dictionary<VgEffectDanger, float> Flavor = new() { [VgEffectDanger.Flavor] = 1 };

    /// <summary>
    ///     A carrier of something that spreads by touch is marked, and the mark only reaches a client whose mob has
    ///     the goggles on and switched on.
    /// </summary>
    [Test]
    public async Task PathogenHudMarks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid viewer = default, sick = default, goggles = default;
        string key = null!;
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            viewer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            sick = entMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, viewer);

            var virus = VgDisease.OfForm(VgPathogenForm.Virus);
            virus.Spread = VgSpread.Blood | VgSpread.Contact;
            diseases.MakeRandom(virus, (50, 50), (100, 100), null, Flavor);
            foreach (var antigen in virus.Antigens)
                diseases.SetAntibody(sick, antigen, 0);
            Assert.That(diseases.Infect(sick, virus, forced: true));
            key = virus.Key;

            goggles = entMan.SpawnEntity("VgClothingEyesScienceGoggles", map.GridCoords);
            Assert.That(entMan.GetComponent<VgPathogenHudComponent>(goggles).On, Is.False, "vg13: they start off");
            Assert.That(entMan.System<InventorySystem>().TryEquip(viewer, goggles, "eyes", force: true));
        });

        await pair.RunTicksSync(90);
        var netSick = entMan.GetNetEntity(sick);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgPathogenMarkComponent>(sick).Kind, Is.EqualTo(VgPathogenMark.Contact));
            Assert.That(entMan.HasComponent<VgPathogenMarkComponent>(viewer), Is.False);
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.HasComponent<VgPathogenMarkComponent>(client.EntMan.GetEntity(netSick)), Is.False,
                "goggles off: the client isn't told");
        });

        await server.WaitPost(() => entMan.System<VgDiseaseSystem>().ToggleHud((goggles, entMan.GetComponent<VgPathogenHudComponent>(goggles)), viewer));
        await pair.RunTicksSync(90);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.HasComponent<VgPathogenMarkComponent>(client.EntMan.GetEntity(netSick)),
                "goggles on: the mark arrives");
        });

        // vg13 healthanalyze(): an unknown strain is named by its form, with its strength.
        await server.WaitAssertion(() =>
        {
            var reading = entMan.System<Content.Server._VG.Medical.VgHealthAnalyzerSystem>().Analyze(null, viewer, sick, true, true, skipChecks: true);
            Assert.That(reading, Does.Contain("Unknown Virus detected in subject's blood. Strength: 50"));
            Assert.That(reading, Does.Not.Contain("No pathogen detected"));
        });

        // Cured: the mark goes.
        await server.WaitPost(() => entMan.System<VgDiseaseSystem>().Cure(sick, key));
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<VgPathogenMarkComponent>(sick), Is.False));
        await client.WaitAssertion(() =>
            Assert.That(client.EntMan.HasComponent<VgPathogenMarkComponent>(client.EntMan.GetEntity(netSick)), Is.False));

        await pair.CleanReturnAsync();
    }

    /// <summary>The viral events wait for medical staff, and make a strain whose badness sets the alert's level.</summary>
    [Test]
    public async Task ViralEvents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var viral = entMan.System<VgViralEventRuleSystem>();
            Assert.That(viral.ActiveMedical(), Is.Zero);
            Assert.That(viral.CanStart(server.ProtoMan.Index<EntityPrototype>("VgViralInfection")), Is.False, "no medical staff");
            Assert.That(viral.CanStart(server.ProtoMan.Index<EntityPrototype>("VgViralOutbreak")), Is.False);
            Assert.That(viral.CanStart(server.ProtoMan.Index<EntityPrototype>("VgPdaSpam")), "other events aren't held back");

            var ticker = entMan.System<ServerGameTicker>();
            Assert.That(ticker.StartGameRule("VgViralOutbreak", out var rule));
            var comp = entMan.GetComponent<VgViralEventRuleComponent>(rule!.Value.Owner);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Source, Is.EqualTo(VgDiseaseSource.Outbreak));
                Assert.That(comp.Badness[VgEffectDanger.Deadly], Is.EqualTo(3));
                Assert.That(comp.Antigens.Keys, Is.EquivalentTo(new[] { VgAntigenFamily.Common, VgAntigenFamily.Rare, VgAntigenFamily.Alien }));
                Assert.That(comp.Level, Is.InRange(1, 8));
            });

            // The alert reads without a station too.
            viral.BiohazardAlert(null, comp.Level);
            ticker.EndGameRule((rule!.Value.Owner, rule.Value.Comp));
        });

        await pair.CleanReturnAsync();
    }
}
