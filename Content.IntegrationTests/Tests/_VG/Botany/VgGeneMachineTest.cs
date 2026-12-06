using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.NanoUI;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 seed_machines.dm: the lysis-isolation centrifuge and bioballistic delivery system (VgGeneMachineSystem).</summary>
public sealed class VgGeneMachineTest : InteractionTest
{
    private async Task<EntityUid> SpawnMachine(string id)
    {
        await SpawnTarget(id);
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(5);
        var uid = SEntMan.GetEntity(Target!.Value);
        Assert.That(SEntMan.System<Content.Server.Power.EntitySystems.PowerReceiverSystem>().IsPowered(uid), "powered");
        return uid;
    }

    private IReadOnlyList<EntityUid> Contained(EntityUid machine, string container) =>
        SEntMan.System<SharedContainerSystem>().GetContainer(machine, container).ContainedEntities;

    /// <summary>A click in the NanoUI window, as VgNanoUiSystem passes it on.</summary>
    private async Task Send(EntityUid machine, string action, params (string Key, string Value)[] args)
    {
        await Server.WaitPost(() =>
        {
            Assert.DoesNotThrow(() => SEntMan.System<VgNanoUiSystem>().GetData(machine, SPlayer), "the window has data");
            var ev = new VgNanoActionEvent(SPlayer, action, args.ToDictionary(a => a.Key, a => a.Value));
            SEntMan.EventBus.RaiseLocalEvent(machine, ref ev);
        });
        await RunTicks(1);
    }

    [Test]
    public async Task ExtractThenPurgeIntoAnotherLine()
    {
        // The centrifuge scans an apple packet and copies its development genes onto a blank disk.
        var extractor = await SpawnMachine("VgBotanyExtractor");
        await InteractUsing("VgSeedsAppleseed");
        await InteractUsing("VgFloraDisk");
        Assert.That(Contained(extractor, "vg_gene_seed"), Has.Count.EqualTo(1));
        var disk = Contained(extractor, "vg_gene_disk").Single();

        await Send(extractor, "scan_genome");
        Assert.That(Contained(extractor, "vg_gene_seed"), Is.Empty);
        var comp = SEntMan.GetComponent<VgGeneMachineComponent>(extractor);
        Assert.That(comp.Genetics?.DisplayName, Is.EqualTo("apple tree"));
        Assert.That(comp.Active);

        // Busy: nothing else happens until the task is done.
        await Send(extractor, "get_gene", ("gene", nameof(VgPlantGene.Development)));
        Assert.That(SEntMan.GetComponent<VgFloraDiskComponent>(disk).Genes, Is.Empty);

        await RunTicks(Pair.SecondsToTicks(6));
        await Send(extractor, "get_gene", ("gene", nameof(VgPlantGene.Development)));
        await RunTicks(Pair.SecondsToTicks(6));
        Assert.That(Contained(extractor, "vg_gene_disk"), Is.Empty, "the disk comes out when the task ends");
        Assert.That(SEntMan.GetComponent<VgFloraDiskComponent>(disk).Genes.Single().Gene, Is.EqualTo(VgPlantGene.Development));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(disk).EntityName, Does.Contain("(development"));

        // The delivery system purges a banana packet's development genes with the apple's.
        var editor = await SpawnMachine("VgBotanyEditor");
        await InteractUsing("VgSeedsBananaseed");
        var packet = Contained(editor, "vg_gene_seed").Single();
        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            SEntMan.System<SharedTransformSystem>().AttachToGridOrMap(disk);
            Assert.That(containers.Insert(disk, containers.GetContainer(editor, "vg_gene_disk")));
        });

        await Send(editor, "toggle_mode");
        Assert.That(SEntMan.GetComponent<VgGeneMachineComponent>(editor).Mode, Is.EqualTo(VgGeneGunMode.Purge));
        await Send(editor, "apply_gene");
        await RunTicks(Pair.SecondsToTicks(6));

        var packetComp = SEntMan.GetComponent<VgSeedPacketComponent>(packet);
        var line = packetComp.Data!;
        Assert.That(packetComp.Seed, Is.Null);
        Assert.That(line.DisplayName, Is.EqualTo("modified banana tree"));
        var apple = ProtoMan.Index<VgSeedPrototype>("VgSeedApple").Seed;
        Assert.That(line.Yield, Is.EqualTo(apple.Yield));
        Assert.That(line.Production, Is.EqualTo(apple.Production));
        Assert.That(line.Maturation, Is.EqualTo(apple.Maturation));
        Assert.That(line.HarvestRepeat, Is.EqualTo(apple.HarvestRepeat));
        Assert.That(line.IdealLight, Is.EqualTo(ProtoMan.Index<VgSeedPrototype>("VgSeedBanana").Seed.IdealLight), "other genes stay");

        // Ejected, the new line gets its variety number.
        await Send(editor, "eject_packet");
        Assert.That(Contained(editor, "vg_gene_seed"), Is.Empty);
        Assert.That(line.Uid, Is.Not.EqualTo(0));
    }

    [Test]
    public async Task DiskRules()
    {
        // The delivery system takes only disks with genes; the centrifuge only blank ones.
        var editor = await SpawnMachine("VgBotanyEditor");
        await InteractUsing("VgFloraDisk");
        Assert.That(Contained(editor, "vg_gene_disk"), Is.Empty);

        var extractor = await SpawnMachine("VgBotanyExtractor");
        await InteractUsing("VgFloraDisk");
        Assert.That(Contained(extractor, "vg_gene_disk"), Has.Count.EqualTo(1));
    }
}
