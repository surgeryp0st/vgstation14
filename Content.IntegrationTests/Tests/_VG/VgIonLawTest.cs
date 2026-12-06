#nullable enable
using System.Linq;
using Content.Server._VG.Silicons;
using Content.Server.Silicons.Laws;
using Content.Shared.Dataset;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Silicons.Laws.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 ion laws (ion_storm.dm): generate_ion_law() text, add_ion_law() stacking on top of the laws without touching
///     them, who an ion storm reaches (not derelict borgs), derelict borgs' SS14 corruption carrying vg13 text, and
///     ion storm bots being emagged.
/// </summary>
[TestFixture]
public sealed class VgIonLawTest
{
    [Test]
    public async Task GeneratesWholeLaws()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ion = server.EntMan.System<VgIonLawSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var prefixes = proto.Index<DatasetPrototype>("VgIonPrefix").Values;
            for (var i = 0; i < 300; i++)
            {
                var law = ion.Generate(syndicate: i % 2 == 0);
                Assert.That(law, Is.Not.Empty);
                Assert.That(law, Does.Not.Contain("{").And.Not.Contain("vg-ion-"), law);
                Assert.That(prefixes.Any(p => law.StartsWith(p)), law);
                Assert.That(law.Contains('.'), law);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task IonLawsStackOnTop()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ion = entMan.System<VgIonLawSystem>();
        var laws = entMan.System<SiliconLawSystem>();

        await server.WaitAssertion(() =>
        {
            var borg = entMan.SpawnEntity("PlayerBorgBattery", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var before = laws.GetLaws(borg).Laws.Select(l => l.LawString).ToList();
            Assert.That(before, Is.Not.Empty);

            ion.AddIonLaw(borg, "first ion law");
            ion.AddIonLaw(borg, "second ion law");

            var after = laws.GetLaws(borg).Laws;
            Assert.That(after, Has.Count.EqualTo(before.Count + 2));
            Assert.That(after[0].LawString, Is.EqualTo("first ion law"));
            Assert.That(after[1].LawString, Is.EqualTo("second ion law"));
            Assert.That(after[0].Corrupted && after[1].Corrupted);
            Assert.That(after.Skip(2).Select(l => l.LawString), Is.EqualTo(before), "an ion storm adds, it never changes the laws");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StormTargetsAndDerelicts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ion = entMan.System<VgIonLawSystem>();
        var laws = entMan.System<SiliconLawSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var borg = entMan.SpawnEntity("PlayerBorgBattery", coords);
            var derelict = entMan.SpawnEntity("PlayerBorgDerelict", coords);

            var targets = ion.IonStormTargets(null);
            Assert.That(targets, Does.Contain(borg));
            Assert.That(targets, Does.Not.Contain(derelict), "derelict borgs aren't linked to an AI");

            // Derelicts keep SS14's corruption (lawset swaps included), but the law it adds is vg13's.
            var prefixes = proto.Index<DatasetPrototype>("VgIonPrefix").Values;
            Assert.That(entMan.HasComponent<StartIonStormedComponent>(derelict));
            Assert.That(laws.GetLaws(derelict).Laws.Any(l => prefixes.Any(p => l.LawString.StartsWith(p))),
                string.Join(" / ", laws.GetLaws(derelict).Laws.Select(l => l.LawString)));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StormEmagsBots()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var rule = entMan.System<VgIonStormRuleSystem>();
        var emag = entMan.System<EmagSystem>();

        await server.WaitAssertion(() =>
        {
            var medibot = entMan.SpawnEntity("MobMedibot", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(emag.CheckFlag(medibot, EmagType.Interaction), Is.False);
            rule.EmagBot(medibot);
            Assert.That(entMan.HasComponent<EmaggedComponent>(medibot));
            Assert.That(emag.CheckFlag(medibot, EmagType.Interaction));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LoicNeedsStation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var loic = entMan.System<VgLoicRemoteSystem>();

        await server.WaitAssertion(() =>
        {
            var remote = entMan.SpawnEntity("VgLoicRemote", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(loic.Fire((remote, entMan.GetComponent<VgLoicRemoteComponent>(remote)), null), Is.False,
                "vg13: the remote can't establish a connection off the station");
        });

        await pair.CleanReturnAsync();
    }
}
