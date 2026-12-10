using System.Collections.Generic;
using System.Linq;
using Content.Client._VG.NanoUI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Research;
using Content.Shared.Power.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Research;

/// <summary>Every menu of the R&amp;D console and the server controller draws from the server's data without errors.</summary>
public sealed class VgRdConsoleWindowTest : InteractionTest
{
    private static readonly (string Screen, string Text)[] ConsoleScreens =
    {
        ("main", "Current Research Levels"),
        ("research", "Materials Research"),
        ("settings", "Device Linkage Menu"),
        ("linkage", "Protolathe"),
        ("analyzer", "No Item Loaded"),
        ("lathe", "Basic Capacitor"),
        ("lathe_queue", "Start Building"),
        ("lathe_resources", "Iron"),
        ("imprinter", "NO CIRCUIT IMPRINTER"),
    };

    [Test]
    public async Task ConsoleMenusDraw()
    {
        await SpawnTarget("VgRdConsoleCore");
        var console = STarget!.Value;
        EntityUid analyzer = default, lathe = default, control = default, rdServer = default;
        await Server.WaitPost(() =>
        {
            var power = SEntMan.System<SharedPowerReceiverSystem>();
            analyzer = SEntMan.SpawnEntity("VgDestructiveAnalyzer", SEntMan.GetCoordinates(TargetCoords));
            lathe = SEntMan.SpawnEntity("VgProtolathe", SEntMan.GetCoordinates(TargetCoords));
            control = SEntMan.SpawnEntity("VgRdServerControl", SEntMan.GetCoordinates(TargetCoords));
            rdServer = SEntMan.SpawnEntity("VgRdServerCore", SEntMan.GetCoordinates(TargetCoords));
            foreach (var uid in new[] { console, analyzer, lathe, control, rdServer })
            {
                power.SetNeedsPower(uid, false);
            }
            var rd = SEntMan.GetComponent<VgRdConsoleComponent>(console);
            rd.LinkPending = false;
            rd.Analyzer = analyzer;
            rd.Protolathe = lathe;
            SEntMan.GetComponent<VgDestructiveAnalyzerComponent>(analyzer).Console = console;
            var fab = SEntMan.GetComponent<VgFabricatorComponent>(lathe);
            fab.Console = console;
            fab.Materials["iron"] = 37500;
            fab.Materials["glass"] = 3750;
        });

        foreach (var (screen, text) in ConsoleScreens)
        {
            await CheckDraws(console, "rdconsole", screen, text,
                () => SEntMan.GetComponent<VgRdConsoleComponent>(console).Screen = screen);
        }

        await CheckDraws(control, "rdservercontrol", "main", "Core R&D Server", () => { });
        await CheckDraws(control, "rdservercontrol", "data", "Basic Capacitor", () =>
        {
            var comp = SEntMan.GetComponent<VgRdServerControlComponent>(control);
            comp.Screen = "data";
            comp.Server = rdServer;
        });
        await CheckDraws(control, "rdservercontrol", "access", "Access Rights", () =>
            SEntMan.GetComponent<VgRdServerControlComponent>(control).Screen = "access");
    }

    private async Task CheckDraws(EntityUid uid, string template, string screen, string text, Action setUp)
    {
        VgNanoValue data = default!;
        await Server.WaitAssertion(() =>
        {
            setUp();
            data = SEntMan.System<VgNanoUiSystem>().GetData(uid, SPlayer);
        });

        VgNanoWindow window = default!;
        await Client.WaitPost(() =>
        {
            window = new VgNanoWindow();
            window.OpenCentered();
            window.ShowPreview(template, data);
        });
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.View.Errors, Is.Empty, $"{template} {screen}: {string.Join(", ", window.View.Errors)}");
            var texts = Descendants(window).OfType<Label>().Where(l => l.Visible).Select(l => l.Text ?? "").ToList();
            texts.AddRange(Descendants(window).OfType<RichTextLabel>().Where(l => l.Visible).Select(l => l.GetMessage() ?? ""));
            texts.AddRange(Descendants(window).OfType<Button>().Where(b => b.Visible).Select(b => b.Label.Text ?? ""));
            // Words wrap into labels of their own: compare without whitespace.
            var all = string.Concat(string.Concat(texts).Where(c => !char.IsWhiteSpace(c)));
            Assert.That(all, Does.Contain(string.Concat(text.Where(c => !char.IsWhiteSpace(c)))), $"{template} {screen} shows \"{text}\"");
            window.Close();
        });
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }
}
