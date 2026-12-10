using Content.Server._VG.Research;
using Content.Shared._VG.Research;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._VG.Research;

/// <summary>
///     vg13 code/modules/research: tech levels and design unlocks, the destructive analyzer raising the console's tech,
///     the protolathe building a stock part from sheets with vg13's costs, and syncing with a server.
/// </summary>
[TestFixture]
[TestOf(typeof(VgResearchSystem))]
public sealed class VgResearchTest
{
    [Test]
    public async Task ResearchData()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var research = server.EntMan.System<VgResearchSystem>();
            var files = research.NewFiles();
            Assert.That(files.Level("materials"), Is.EqualTo(1));
            Assert.That(files.Tech.ContainsKey("nanotrasen"), Is.False, "hidden techs start unknown");
            Assert.That(files.Designs, Does.Contain("basic_capacitor"), "level 1 designs are known from the start");
            Assert.That(files.Designs, Does.Not.Contain("adv_capacitor"));

            // vg13 UpdateTech(): known = max(known + 1, level - 1) when the item's level is at least the known one.
            research.UpdateTech(files, "powerstorage", 1);
            Assert.That(files.Level("powerstorage"), Is.EqualTo(2));
            research.UpdateTech(files, "powerstorage", 1);
            Assert.That(files.Level("powerstorage"), Is.EqualTo(2), "a lower level teaches nothing");
            research.UpdateTech(files, "powerstorage", 6);
            Assert.That(files.Level("powerstorage"), Is.EqualTo(5));
            research.Refresh(files);
            Assert.That(files.Designs, Does.Contain("adv_capacitor"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnalyzerAndProtolathe()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid console = default, analyzer = default, lathe = default;

        await server.WaitAssertion(() =>
        {
            var power = entMan.System<SharedPowerReceiverSystem>();
            console = entMan.SpawnEntity("VgRdConsoleCore", map.GridCoords);
            analyzer = entMan.SpawnEntity("VgDestructiveAnalyzer", map.GridCoords);
            lathe = entMan.SpawnEntity("VgProtolathe", map.GridCoords);
            foreach (var uid in new[] { console, analyzer, lathe })
            {
                power.SetNeedsPower(uid, false);
            }

            // The test map has no vg13 areas: link by hand, as SyncDevices does.
            var rd = entMan.GetComponent<VgRdConsoleComponent>(console);
            rd.LinkPending = false;
            rd.Analyzer = analyzer;
            rd.Protolathe = lathe;
            entMan.GetComponent<VgDestructiveAnalyzerComponent>(analyzer).Console = console;
            entMan.GetComponent<VgFabricatorComponent>(lathe).Console = console;

            // The protolathe board: engineering 2, programming 3.
            var board = entMan.SpawnEntity("ProtolatheMachineCircuitboard", map.GridCoords);
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(board, containers.GetContainer(analyzer, VgDestructiveAnalyzerComponent.Container)));
        });

        // Power comes on with the next power update.
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var rd = entMan.GetComponent<VgRdConsoleComponent>(console);
            entMan.System<VgResearchSystem>().Deconstruct((console, rd), null);
            Assert.That(rd.BusyScreen, Is.EqualTo("process"));
        });

        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var rd = entMan.GetComponent<VgRdConsoleComponent>(console);
            Assert.That(rd.Files.Level("programming"), Is.EqualTo(2), "max(1 + 1, 3 - 1)");
            Assert.That(rd.Files.Level("engineering"), Is.EqualTo(2));
            var held = entMan.System<SharedContainerSystem>().GetContainer(analyzer, VgDestructiveAnalyzerComponent.Container);
            Assert.That(held.ContainedEntities, Is.Empty, "the board is destroyed");

            // Sheets in: 3750 cm3 each.
            var fab = entMan.GetComponent<VgFabricatorComponent>(lathe);
            Assert.That(fab.MaxStorage, Is.EqualTo(562500), "basic matter bins");
            fab.Materials["iron"] = 3750;
            fab.Materials["glass"] = 3750;

            // Materials 1 and basic manipulators: no saving.
            Assert.That(fab.ResourceCoeff, Is.EqualTo(1f));
            entMan.System<VgFabricatorSystem>().Enqueue(lathe, rd.Files, "basic_capacitor", 2);
            Assert.That(fab.Queue, Has.Count.EqualTo(2));
        });

        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            var fab = entMan.GetComponent<VgFabricatorComponent>(lathe);
            Assert.That(fab.Queue, Is.Empty);
            Assert.That(fab.Materials["iron"], Is.EqualTo(3650), "two capacitors at 50 iron each");
            Assert.That(fab.Materials["glass"], Is.EqualTo(3650));
            var built = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "VgCapacitor")
                    built++;
            }
            Assert.That(built, Is.EqualTo(2));

            // Sheets out: only whole sheets (3650 cm3 is less than one).
            entMan.System<VgFabricatorSystem>().EjectSheets(lathe, "iron", 1);
            Assert.That(fab.Materials["iron"], Is.EqualTo(3650));
            fab.Materials["iron"] = 7600;
            entMan.System<VgFabricatorSystem>().EjectSheets(lathe, "iron", 5);
            Assert.That(fab.Materials["iron"], Is.EqualTo(100), "two sheets out");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ServerSync()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid core = default, robotics = default, rdServer = default;

        await server.WaitAssertion(() =>
        {
            var power = entMan.System<SharedPowerReceiverSystem>();
            core = entMan.SpawnEntity("VgRdConsoleCore", map.GridCoords);
            robotics = entMan.SpawnEntity("VgRdConsoleRobotics", map.GridCoords);
            rdServer = entMan.SpawnEntity("VgRdServerCore", map.GridCoords);
            foreach (var uid in new[] { core, robotics, rdServer })
            {
                power.SetNeedsPower(uid, false);
            }

            var research = entMan.System<VgResearchSystem>();
            var coreFiles = entMan.GetComponent<VgRdConsoleComponent>(core).Files;
            research.UpdateTech(coreFiles, "materials", 5);
            research.Sync((core, entMan.GetComponent<VgRdConsoleComponent>(core)));
            research.Sync((robotics, entMan.GetComponent<VgRdConsoleComponent>(robotics)));
        });

        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            var serverFiles = entMan.GetComponent<VgRdServerComponent>(rdServer).Files;
            Assert.That(serverFiles.Level("materials"), Is.EqualTo(4), "the core console uploads to the core server");
            Assert.That(entMan.GetComponent<VgRdConsoleComponent>(robotics).Files.Level("materials"), Is.EqualTo(1),
                "the core server doesn't let robotics download (vg13: download 1 only)");
        });

        await pair.CleanReturnAsync();
    }
}
