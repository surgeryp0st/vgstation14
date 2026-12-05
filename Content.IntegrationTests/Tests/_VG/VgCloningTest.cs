using System.Linq;
using Content.Server._VG.Cloning;
using Content.Shared._VG.Cloning;
using Content.Shared._VG.Genetics;
using Content.Shared.Construction;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 cloning.dm and computer/cloning.dm: scanning someone into a record and growing them a new body.</summary>
[TestFixture]
public sealed class VgCloningTest
{
    [Test]
    public async Task ScanCloneAndEject()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();

        EntityUid console = default, scanner = default, pod = default, subject = default, mindId = default;
        await server.WaitAssertion(() =>
        {
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 6; x++)
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var power = entMan.System<SharedPowerReceiverSystem>();
            scanner = entMan.SpawnEntity("VgDnaScanner", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            console = entMan.SpawnEntity("VgCloningConsole", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            pod = entMan.SpawnEntity("CloningPod", new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            power.SetNeedsPower(scanner, false);
            power.SetNeedsPower(console, false);
            power.SetNeedsPower(pod, false);

            subject = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, -0.5f, 0.5f));
            var minds = entMan.System<SharedMindSystem>();
            mindId = minds.CreateMind(player.UserId);
            minds.TransferTo(mindId, subject);
            entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>()
                .TrySetStatusEffectDuration(subject, VgCloningPodSystem.ClumsyStatus);

            var containers = entMan.System<SharedContainerSystem>();
            containers.Insert(subject, containers.GetContainer(scanner, VgDnaScannerComponent.ContainerId));
        });

        await server.WaitRunTicks(5);

        Entity<VgCloningConsoleComponent> ent = default;
        await server.WaitAssertion(() =>
        {
            ent = (console, entMan.GetComponent<VgCloningConsoleComponent>(console));
            var consoles = entMan.System<VgCloningConsoleSystem>();
            consoles.UpdateModules(ent);
            Assert.That(ent.Comp.Scanners, Is.EquivalentTo(new[] { scanner }), "the DNA modifier beside it");
            Assert.That(ent.Comp.Pods, Is.EquivalentTo(new[] { pod }), "the pod within seven tiles");
            Assert.That(entMan.GetComponent<VgCloningPodComponent>(pod).Biomass, Is.EqualTo(VgCloningPodComponent.CloneBiomass),
                "SS14's cloning pod id is vg13's full pod");

            consoles.Handle(ent, subject, new VgCloningConsoleMessage(VgCloningConsoleAction.Scan, 0));
            Assert.That(ent.Comp.Scanning, Is.EqualTo(scanner), "a scan takes two seconds");
        });

        await server.WaitRunTicks((int) (server.Timing.TickRate * 2.5f));

        await server.WaitAssertion(() =>
        {
            Assert.That(ent.Comp.Scanning, Is.Null);
            Assert.That(ent.Comp.ScanTemp, Is.EqualTo("Subject successfully scanned."));
            Assert.That(ent.Comp.Records, Has.Count.EqualTo(1));
            var record = ent.Comp.Records[0];
            Assert.That(record.Mind, Is.EqualTo(mindId));
            Assert.That(record.UserId, Is.EqualTo(player.UserId));

            // The same person again.
            var consoles = entMan.System<VgCloningConsoleSystem>();
            consoles.ScanMob(ent, subject);
            Assert.That(ent.Comp.ScanTemp, Is.EqualTo("Subject already in database."));

            // Cloning someone who's alive does nothing.
            consoles.Handle(ent, subject, new VgCloningConsoleMessage(VgCloningConsoleAction.ViewRecord, 0));
            Assert.That(ent.Comp.Menu, Is.EqualTo(3));
            consoles.Handle(ent, subject, new VgCloningConsoleMessage(VgCloningConsoleAction.Clone));
            Assert.That(ent.Comp.Temp, Does.Contain("Cloning cycle aborted"), "the mind's body isn't dead");

            entMan.System<MobStateSystem>().ChangeMobState(subject, MobState.Dead);
            consoles.Handle(ent, subject, new VgCloningConsoleMessage(VgCloningConsoleAction.Clone));
            Assert.That(ent.Comp.Temp, Is.EqualTo("Initiating cloning cycle..."));
            Assert.That(ent.Comp.Records, Is.Empty, "the record is used up");
            Assert.That(ent.Comp.Menu, Is.EqualTo(1));
        });

        EntityUid clone = default;
        await server.WaitAssertion(() =>
        {
            var pods = entMan.System<VgCloningPodSystem>();
            var occupants = pods.Occupants(pod);
            Assert.That(occupants, Has.Count.EqualTo(1));
            clone = occupants[0];

            var mind = entMan.GetComponent<MindComponent>(mindId);
            Assert.That(mind.OwnedEntity, Is.EqualTo(clone), "the mind moves into the clone");
            Assert.That(entMan.HasComponent<VgInsideClonePodComponent>(clone));

            var old = entMan.GetComponent<VgDnaComponent>(subject);
            var dna = entMan.GetComponent<VgDnaComponent>(clone);
            Assert.That(dna.UI, Is.EqualTo(old.UI));
            Assert.That(dna.SE, Is.EqualTo(old.SE));
            Assert.That(dna.UniqueEnzymes, Is.EqualTo(old.UniqueEnzymes));
            Assert.That(dna.RealName, Is.EqualTo(old.RealName));
            Assert.That(entMan.GetComponent<MetaDataComponent>(clone).EntityName, Is.EqualTo(old.RealName));
            Assert.That(dna.TimesCloned, Is.EqualTo(1));
            Assert.That(entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>()
                .TryGetStatusEffect(clone, VgCloningPodSystem.ClumsyStatus, out _), "a clown's clone is clumsy");

            var podComp = entMan.GetComponent<VgCloningPodComponent>(pod);
            Assert.That(podComp.Locked && podComp.Working);
            Assert.That(podComp.HealLevel, Is.InRange(10, 40));

            var damage = entMan.System<DamageableSystem>().GetAllDamage(clone).DamageDict;
            Assert.That(damage["Clone"].Float(), Is.InRange(140f, 150f), "vg13 adjustCloneLoss(150)");

            // One process tick heals one point of it.
            var before = damage["Clone"].Float();
            pods.Process((pod, podComp));
            Assert.That(entMan.System<DamageableSystem>().GetAllDamage(clone).DamageDict["Clone"].Float(),
                Is.EqualTo(before - 1).Within(0.01f));

            // Healed past the heal level: the next tick lets the clone out.
            var proto = server.ProtoMan.Index<DamageTypePrototype>("Clone");
            entMan.System<DamageableSystem>().TryChangeDamage(clone, new DamageSpecifier(proto, -200), true);
            podComp.EjectWaitUntil = TimeSpan.Zero;
            pods.Process((pod, podComp));

            Assert.That(pods.Occupants(pod), Is.Empty, "ejected");
            Assert.That(entMan.HasComponent<VgInsideClonePodComponent>(clone), Is.False);
            Assert.That(podComp.Locked || podComp.Working, Is.False);
            Assert.That(podComp.Biomass, Is.EqualTo(0), "a clone takes 150 biomass");
            Assert.That(ent.Comp.Temp, Is.EqualTo("Clone Process Complete."), "the pod tells the console");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task PodOutputDeconstructAndSuicide()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var player = server.ResolveDependency<IPlayerManager>().Sessions.Single();

        await server.WaitAssertion(() =>
        {
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = 0; x <= 2; x++)
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var pods = entMan.System<VgCloningPodSystem>();
            var pod = entMan.SpawnEntity("VgCloningPodFull", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var comp = entMan.GetComponent<VgCloningPodComponent>(pod);
            var tech = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));

            // A multitool sets the output side: none, north, east...
            pods.CycleOutput((pod, comp), tech);
            pods.CycleOutput((pod, comp), tech);
            Assert.That(comp.OutputDir, Is.EqualTo(Direction.East));

            // A malfunction's gibs come out on that side.
            comp.Mess = true;
            Assert.That(pods.GoOut((pod, comp)));
            var lookup = entMan.System<EntityLookupSystem>();
            var east = lookup.GetEntitiesInRange(new EntityCoordinates(map.Grid, 1.5f, 0.5f), 0.3f)
                .Count(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "VgGibsCore");
            Assert.That(east, Is.EqualTo(1), "out the east side");

            // Taken apart, its biomass comes out as syntiflesh: 150 is three pieces.
            entMan.EventBus.RaiseLocalEvent(pod, new MachineDeconstructedEvent());
            var meat = lookup.GetEntitiesInRange(new EntityCoordinates(map.Grid, 0.5f, 0.5f), 0.3f)
                .Count(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "VgFoodMeatSyntiflesh");
            Assert.That(meat, Is.EqualTo(3));
            Assert.That(comp.Biomass, Is.Zero);

            // Someone who killed themself can't be scanned.
            var console = entMan.SpawnEntity("VgCloningConsole", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var subject = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(player.UserId);
            minds.TransferTo(mind, subject);
            entMan.AddComponent<VgSuicidedComponent>(mind);
            var consoleEnt = (console, entMan.GetComponent<VgCloningConsoleComponent>(console));
            entMan.System<VgCloningConsoleSystem>().ScanMob(consoleEnt, subject);
            Assert.That(consoleEnt.Item2.ScanTemp, Is.EqualTo("Error: Mental interface failure."));
            Assert.That(consoleEnt.Item2.Records, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }
}
