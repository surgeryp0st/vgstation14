using System.Collections.Generic;
using System.Linq;
using Content.Client._VG.NanoUI;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Content.Server._VG.Genetics;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Radiation;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 dna_modifier.dm and dna_injector.dm: the DNA modifier, its console, injectors and data disks.</summary>
[TestFixture]
public sealed class VgDnaModifierTest
{
    [Test]
    public async Task ScrambleMaths()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var genetics = server.EntMan.System<VgGeneticsSystem>();
            Assert.That(VgGeneticsSystem.GetSubBlock(0xABC, 1), Is.EqualTo(0xA));
            Assert.That(VgGeneticsSystem.GetSubBlock(0xABC, 3), Is.EqualTo(0xC));
            Assert.That(VgGeneticsSystem.SetSubBlock(0xABC, 2, 0x5), Is.EqualTo(0xA5C));

            for (var i = 0; i < 200; i++)
            {
                var target = i % 16;
                var digit = genetics.MiniScrambleTarget(target, 1, 20);
                Assert.That(digit, Is.InRange(Math.Max(0, target - 3), Math.Min(15, target + 3)), "a bell curve around the target");
                Assert.That(genetics.MiniScramble(i % 16, 5, 10), Is.InRange(0, 15));
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConsoleBuffersInjectorsAndPulses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid console = default, scanner = default, subject = default, donor = default, user = default;
        await server.WaitAssertion(() =>
        {
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 2; x++)
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var power = entMan.System<SharedPowerReceiverSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            scanner = entMan.SpawnEntity("VgDnaScanner", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            console = entMan.SpawnEntity("VgDnaConsole", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            power.SetNeedsPower(scanner, false);
            power.SetNeedsPower(console, false);
            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            donor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, -0.5f, 0.5f));
            subject = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, -0.5f, 0.5f));
            containers.Insert(donor, containers.GetContainer(scanner, VgDnaScannerComponent.ContainerId));
        });

        // Powered from the next power update.
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var consoles = entMan.System<VgDnaConsoleSystem>();
            Entity<VgDnaConsoleComponent> ent = (console, entMan.GetComponent<VgDnaConsoleComponent>(console));
            Assert.That(consoles.Scanner(ent)?.Owner, Is.EqualTo(scanner), "the console finds the modifier next to it");

            // Save the donor's SE and identity with enzymes.
            var genetics = entMan.System<VgGeneticsSystem>();
            var donorDna = entMan.GetComponent<VgDnaComponent>(donor);
            var hulk = genetics.GetBlock("HULK");
            genetics.SetSEValue((donor, donorDna), hulk, 0xFFF);
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.SaveSE, 1));
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.SaveUIAndUE, 2));
            Assert.That(ent.Comp.Buffers[0].Types, Is.EqualTo(VgDnaBuffer.SE));
            Assert.That(ent.Comp.Buffers[0].SE[hulk - 1], Is.EqualTo(0xFFF));
            Assert.That(ent.Comp.Buffers[1].UniqueEnzymes, Is.EqualTo(donorDna.UniqueEnzymes));

            // The first injector is 25 s off; a block injector after that.
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CreateInjector, 1, hulk));
            Assert.That(entMan.EntityQuery<VgDnaInjectorComponent>().Count(), Is.Zero, "not ready yet");
            ent.Comp.InjectorReadyAt = TimeSpan.Zero;
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.CreateInjector, 1, hulk));
            var injector = entMan.EntityQuery<VgDnaInjectorComponent>().Single();
            Assert.That(injector.Block, Is.EqualTo(hulk));

            // The window's own block list (vg13's input("Select Block")): every block of the buffer with its hex, and
            // the pick comes back as the injector's block.
            var data = new VgNanoDataEvent(user);
            entMan.EventBus.RaiseLocalEvent(console, ref data);
            var buffers = (System.Collections.IList) ((Dictionary<string, object?>) data.Data!)["buffers"]!;
            var blocks = (System.Collections.IList) ((Dictionary<string, object?>) buffers[0]!)["blocks"]!;
            Assert.That(blocks, Has.Count.EqualTo(ent.Comp.Buffers[0].Blocks.Count));
            Assert.That(((Dictionary<string, object?>) blocks[hulk - 1]!)["hex"], Is.EqualTo("FFF"));
            ent.Comp.InjectorReadyAt = TimeSpan.Zero;
            var pick = new VgNanoActionEvent(user, "bufferOption", new Dictionary<string, string>
            {
                ["option"] = "createInjector", ["id"] = "1", ["block"] = "3",
            });
            entMan.EventBus.RaiseLocalEvent(console, ref pick);
            Assert.That(entMan.EntityQuery<VgDnaInjectorComponent>().Count(i => i.Block == 3), Is.EqualTo(1));

            // The injector carries just that block onto someone else.
            var subjectDna = entMan.GetComponent<VgDnaComponent>(subject);
            entMan.System<VgDnaInjectorSystem>().Inject((injector.Owner, injector), (subject, subjectDna));
            Assert.That(genetics.GetSEValue(subjectDna, hulk), Is.EqualTo(0xFFF));
            Assert.That(entMan.GetComponent<VgRadiationComponent>(subject).Radiation, Is.GreaterThan(0));

            // Labels back up to a writable disk; the disk takes the buffer.
            var disk = entMan.SpawnEntity("VgDataDisk", map.GridCoords);
            containers.Insert(disk, containers.EnsureContainer<ContainerSlot>(console, VgDnaConsoleComponent.DiskId));
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.ChangeBlockLabel, hulk, text: "hulk", color: Color.Green));
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.SaveDisk, 2));
            var diskComp = entMan.GetComponent<VgDataDiskComponent>(disk);
            Assert.That(diskComp.Labels[hulk - 1].Name, Is.EqualTo("hulk"));
            Assert.That(diskComp.Record?.UniqueEnzymes, Is.EqualTo(donorDna.UniqueEnzymes));

            // A pulse locks the modifier for its duration.
            consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.PulseSERadiation));
            Assert.That(entMan.GetComponent<VgDnaScannerComponent>(scanner).Locked);
            Assert.That(entMan.System<VgDnaScannerSystem>().GoOut((scanner, entMan.GetComponent<VgDnaScannerComponent>(scanner))),
                Is.False, "nobody gets out while it's locked");
        });

        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgDnaScannerComponent>(scanner).Locked, Is.False, "the lock goes back as it was");
            Assert.That(entMan.GetComponent<VgRadiationComponent>(donor).Radiation, Is.GreaterThan(0));

            // Transfer the saved identity and enzymes onto the subject.
            var containers = entMan.System<SharedContainerSystem>();
            var scannerSystem = entMan.System<VgDnaScannerSystem>();
            Assert.That(scannerSystem.GoOut((scanner, entMan.GetComponent<VgDnaScannerComponent>(scanner))));
            containers.Insert(subject, containers.GetContainer(scanner, VgDnaScannerComponent.ContainerId));
            var consoles = entMan.System<VgDnaConsoleSystem>();
            consoles.Handle((console, entMan.GetComponent<VgDnaConsoleComponent>(console)), user,
                new VgDnaConsoleMessage(VgDnaConsoleAction.Transfer, 2));
        });

        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgDnaComponent>(subject).UniqueEnzymes,
                Is.EqualTo(entMan.GetComponent<VgDnaComponent>(donor).UniqueEnzymes));
            Assert.That(entMan.GetComponent<MetaDataComponent>(subject).EntityName,
                Is.EqualTo(entMan.GetComponent<MetaDataComponent>(donor).EntityName));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PremadeInjectorsAndDisks()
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
            var injector = entMan.SpawnEntity("VgDnaInjectorXraymut", map.GridCoords);
            entMan.System<VgDnaInjectorSystem>().Inject((injector, entMan.GetComponent<VgDnaInjectorComponent>(injector)), (mob, dna));
            Assert.That(genetics.HasGene(mob, "VgGeneXRay"), "a nofail injector turns its gene on");
            Assert.That(entMan.Deleted(injector) || entMan.IsQueuedForDeletion(injector), "used up");

            var monkeyDisk = entMan.GetComponent<VgDataDiskComponent>(entMan.SpawnEntity("VgDataDiskMonkey", map.GridCoords));
            Assert.That(monkeyDisk.ReadOnly);
            Assert.That(monkeyDisk.Record?.SE, Has.Count.EqualTo(VgDna.SeLength));
            Assert.That(monkeyDisk.Record!.SE[genetics.GetBlock("MONKEY") - 1], Is.GreaterThanOrEqualTo(0xDAC));

            var demo = entMan.GetComponent<VgDataDiskComponent>(entMan.SpawnEntity("VgDataDiskDemo", map.GridCoords));
            Assert.That(demo.Record?.Types, Is.EqualTo(VgDnaBuffer.UI | VgDnaBuffer.UE));

            // The scrambler: a new name and enzymes, then an empty syringe.
            var oldName = entMan.GetComponent<MetaDataComponent>(mob).EntityName;
            var oldEnzymes = dna.UniqueEnzymes;
            var scrambler = entMan.SpawnEntity("VgDnaScrambler", map.GridCoords);
            entMan.System<VgDnaInjectorSystem>().Scramble((scrambler, entMan.GetComponent<VgDnaScramblerComponent>(scrambler)), mob, mob);
            Assert.That(entMan.GetComponent<MetaDataComponent>(mob).EntityName, Is.Not.EqualTo(oldName));
            Assert.That(dna.UniqueEnzymes, Is.Not.EqualTo(oldEnzymes));
            Assert.That(dna.UniqueEnzymes, Is.EqualTo(VgGeneticsSystem.Md5(entMan.GetComponent<MetaDataComponent>(mob).EntityName)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The console window is vg13's dna_modifier.tmpl in NanoUI: every menu draws, with the blocks as links.</summary>
    [Test]
    public async Task ConsoleWindowDrawsEveryMenu()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid console = default, user = default;
        await server.WaitAssertion(() =>
        {
            var mapSystem = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 2; x++)
                mapSystem.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            var power = entMan.System<SharedPowerReceiverSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var scanner = entMan.SpawnEntity("VgDnaScanner", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            console = entMan.SpawnEntity("VgDnaConsole", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            power.SetNeedsPower(scanner, false);
            power.SetNeedsPower(console, false);
            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            var subject = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, -0.5f, 0.5f));
            containers.Insert(subject, containers.GetContainer(scanner, VgDnaScannerComponent.ContainerId));
        });
        await server.WaitRunTicks(5);

        foreach (var (menu, heading, minButtons) in new[]
                 {
                     (0, "Modify Unique Identifier", VgDna.UiLength * 4),
                     (1, "Modify Structural Enzymes", VgDna.SeLength * 4),
                     (2, "Transfer Buffers", 3 * 9),
                     (3, "Rejuvenators", 5),
                 })
        {
            VgNanoValue data = default!;
            await server.WaitAssertion(() =>
            {
                var consoles = entMan.System<VgDnaConsoleSystem>();
                Entity<VgDnaConsoleComponent> ent = (console, entMan.GetComponent<VgDnaConsoleComponent>(console));
                consoles.Handle(ent, user, new VgDnaConsoleMessage(VgDnaConsoleAction.SelectMenu, menu));
                data = entMan.System<VgNanoUiSystem>().GetData(console, user);
            });

            VgNanoWindow window = default!;
            await client.WaitPost(() =>
            {
                window = new VgNanoWindow();
                window.OpenCentered();
                window.ShowPreview("dna_modifier", data);
            });
            await client.WaitRunTicks(10);
            await client.WaitAssertion(() =>
            {
                Assert.That(window.View.Errors, Is.Empty, string.Join(", ", window.View.Errors));
                var texts = Descendants(window).OfType<Label>().Where(l => l.Visible).Select(l => l.Text ?? "").ToList();
                var joined = System.Text.RegularExpressions.Regex.Replace(string.Join(" ", texts), @"\s+", " ");
                Assert.That(joined, Does.Contain(heading));
                Assert.That(joined, Does.Contain("=>"), "the occupant's status line");
                Assert.That(Descendants(window).OfType<VgNanoButton>().Count(b => b.Visible), Is.GreaterThanOrEqualTo(minButtons));
                window.Close();
            });
        }

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
                yield return deeper;
        }
    }
}
