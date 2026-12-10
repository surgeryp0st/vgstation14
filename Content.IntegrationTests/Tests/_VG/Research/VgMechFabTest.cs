using System.Collections.Generic;
using System.Linq;
using Content.Client._VG.NanoUI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.NanoUI;
using Content.Server._VG.Research;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Research;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Research;

/// <summary>
///     vg13's exosuit fabricator: its exofab window draws, sync takes the linked console's designs, and a queued robot
///     part is built from its materials.
/// </summary>
public sealed class VgMechFabTest : InteractionTest
{
    private async Task Send(EntityUid machine, string action, params (string Key, string Value)[] args)
    {
        await Server.WaitPost(() =>
        {
            var ev = new VgNanoActionEvent(SPlayer, action, args.ToDictionary(a => a.Key, a => a.Value));
            SEntMan.EventBus.RaiseLocalEvent(machine, ref ev);
        });
        await RunTicks(1);
    }

    [Test]
    public async Task SyncQueueBuild()
    {
        await SpawnTarget("VgMechFab");
        var fab = STarget!.Value;
        EntityUid console = default;
        await Server.WaitPost(() =>
        {
            var power = SEntMan.System<SharedPowerReceiverSystem>();
            console = SEntMan.SpawnEntity("VgRdConsoleRobotics", SEntMan.GetCoordinates(TargetCoords));
            power.SetNeedsPower(fab, false);
            power.SetNeedsPower(console, false);
            var rd = SEntMan.GetComponent<VgRdConsoleComponent>(console);
            rd.LinkPending = false;
            rd.Linked.Add(fab);
            var comp = SEntMan.GetComponent<VgFabricatorComponent>(fab);
            comp.Console = console;
            Assert.That(comp.MaxStorage, Is.EqualTo(937500));
            comp.Materials["iron"] = 100000;
            // The console knows more than the fabricator: reinforced cyborg torsos need engineering and materials 4.
            SEntMan.System<VgResearchSystem>().UpdateTech(rd.Files, "engineering", 5);
            SEntMan.System<VgResearchSystem>().UpdateTech(rd.Files, "materials", 5);
            SEntMan.System<VgResearchSystem>().Refresh(rd.Files);
            Assert.That(comp.Files.Designs, Does.Not.Contain("ref_robot_torso"));
        });
        await RunTicks(2);

        await Send(fab, "sync", ("sync", "1"));
        await RunSeconds(4);

        string key = default!;
        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<VgFabricatorComponent>(fab);
            Assert.That(comp.Files.Designs, Does.Contain("ref_robot_torso"), "sync brought the console's designs");
            var robot = SEntMan.System<VgFabricatorSystem>().PartSets(comp)["Robot"];
            var index = robot.FindIndex(d => d.ID == "robot_head");
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            key = $"{index + 1}Robot";
            comp.TimeCoeff = 0.1f; // 2.5 s instead of 25
        });

        await Send(fab, "add_to_queue", ("add_to_queue", key));
        await Send(fab, "process_queue", ("process_queue", ""));
        await RunSeconds(4);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<VgFabricatorComponent>(fab);
            Assert.That(comp.Queue, Is.Empty);
            Assert.That(comp.Materials["iron"], Is.EqualTo(78000), "the head's 25000 iron, 12% off with materials 4");
            var heads = 0;
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "VgRobotPartHead")
                    heads++;
            }
            Assert.That(heads, Is.EqualTo(1));
        });

        // The window draws its screens without errors.
        foreach (var screen in new[] { 1, 11, 31, 33 })
        {
            await Send(fab, "screen", ("screen", screen.ToString()));
            VgNanoValue data = default!;
            await Server.WaitAssertion(() => data = SEntMan.System<VgNanoUiSystem>().GetData(fab, SPlayer));
            VgNanoWindow window = default!;
            await Client.WaitPost(() =>
            {
                window = new VgNanoWindow();
                window.OpenCentered();
                window.ShowPreview("exofab", data);
            });
            await RunTicks(3);
            await Client.WaitAssertion(() =>
            {
                Assert.That(window.View.Errors, Is.Empty, $"screen {screen}: {string.Join(", ", window.View.Errors)}");
                window.Close();
            });
        }
    }
}
