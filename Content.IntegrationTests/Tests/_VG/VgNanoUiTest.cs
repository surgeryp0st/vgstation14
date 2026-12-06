using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._VG.NanoUI;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
public sealed class VgNanoUiTest
{
    private sealed record TestData(string Name, float Pressure, bool ValveOpen, List<int> Numbers, Dictionary<string, string> Map, EntityUid Nobody);

    [Test]
    public async Task DataConverts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var value = VgNanoConvert.From(new TestData("Tank", 1.5f, true, new() { 1, 2 }, new() { ["Key"] = "v" }, EntityUid.Invalid), server.EntMan);
            Assert.That(value.Kind, Is.EqualTo(VgNanoKind.Map));
            Assert.That(value.Fields!.Keys, Is.EquivalentTo(new[] { "name", "pressure", "valveOpen", "numbers", "map", "nobody" }));
            Assert.That(value.Get("name").Text, Is.EqualTo("Tank"));
            Assert.That(value.Get("pressure").Number, Is.EqualTo(1.5));
            Assert.That(value.Get("valveOpen").Kind, Is.EqualTo(VgNanoKind.Bool));
            Assert.That(value.Get("numbers").Items!.Select(i => i.Number), Is.EqualTo(new[] { 1d, 2d }));
            Assert.That(value.Get("map").Get("Key").Text, Is.EqualTo("v"), "dictionary keys stay as written");
            Assert.That(value.Get("nobody").IsNull);

            var anon = VgNanoConvert.From(new { Count = 3, Mode = VgNanoStatus.Update }, server.EntMan);
            Assert.That(anon.Get("count").Number, Is.EqualTo(3));
            Assert.That(anon.Get("mode").Text, Is.EqualTo("Update"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WindowGetsDataAndSendsActions()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var sEntMan = server.EntMan;
        var sUi = sEntMan.System<UserInterfaceSystem>();
        var transform = sEntMan.System<TransformSystem>();

        EntityUid human = default;
        EntityUid console = default;
        await server.WaitPost(() =>
        {
            var air = new Content.Shared.Atmos.GasMixture(Content.Shared.Atmos.Atmospherics.CellVolume) { Temperature = Content.Shared.Atmos.Atmospherics.T20C };
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, 82.10312f);
            sEntMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            human = sEntMan.SpawnEntity("MobHuman", map.GridCoords);
            console = sEntMan.SpawnEntity("VgNanoDemo", map.GridCoords.Offset(new Vector2(1, 0)));
            var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
            server.ResolveDependency<IPlayerManager>().SetAttachedEntity(session, human);
            sUi.OpenUi(console, VgNanoUiKey.Key, human);
        });

        await pair.RunTicksSync(20);

        VgNanoBoundUserInterface? bui = null;
        await client.WaitAssertion(() =>
        {
            var cEntMan = client.EntMan;
            var cConsole = cEntMan.GetEntity(sEntMan.GetNetEntity(console));
            Assert.That(cEntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cConsole, VgNanoUiKey.Key, out bui), "the window opened");
            var view = bui!.Window!.View;
            Assert.Multiple(() =>
            {
                Assert.That(view.Template, Is.EqualTo("nano_demo"));
                Assert.That(view.Data.Get("name").Text, Is.EqualTo("Canister (Oxygen)"), "got the sample data");
                Assert.That(view.Status, Is.EqualTo(VgNanoStatus.Interactive), "a tile away is interactive");
                Assert.That(view.Errors, Is.Empty, "the demo template draws without errors");
                Assert.That(view.ChildCount, Is.GreaterThan(1), "something was drawn");
            });

            bui.SendMessage(new VgNanoActionMessage("releasePressure", new Dictionary<string, string> { ["value"] = "250" }));
        });

        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            var demo = sEntMan.GetComponent<VgNanoDemoComponent>(console);
            Assert.That(demo.Data!["releasePressure"].Number, Is.EqualTo(250), "the action reached the machine");
            Assert.That(demo.Data["lastAction"].Text, Is.EqualTo("releasePressure"));
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(bui!.Window!.View.Data.Get("releasePressure").Number, Is.EqualTo(250), "the change came back as a patch");
        });

        // Three tiles away the window goes red: no updates and no actions.
        await server.WaitPost(() => transform.SetCoordinates(human, map.GridCoords.Offset(new Vector2(-2, 0))));
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.7f)); // past the 2 s update interval
        await client.WaitAssertion(() =>
        {
            Assert.That(bui!.Window!.View.Status, Is.EqualTo(VgNanoStatus.Disabled));
            bui.SendMessage(new VgNanoActionMessage("valveOpen", new Dictionary<string, string> { ["value"] = "1" }));
        });
        await pair.RunTicksSync(20);
        await server.WaitAssertion(() =>
        {
            var demo = sEntMan.GetComponent<VgNanoDemoComponent>(console);
            Assert.That(demo.Data!["valveOpen"].Truthy, Is.False, "a disabled user's action is refused");
        });

        // Past four tiles it closes.
        await server.WaitPost(() => transform.SetCoordinates(human, map.GridCoords.Offset(new Vector2(-5, 0))));
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.7f)); // past the 2 s update interval
        await server.WaitAssertion(() =>
        {
            Assert.That(sUi.IsUiOpen(console, VgNanoUiKey.Key, human), Is.False);
            Assert.That(sEntMan.GetComponent<VgNanoUiComponent>(console).Viewers, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }
}
