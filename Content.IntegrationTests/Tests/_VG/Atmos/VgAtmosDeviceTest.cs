using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Atmos.Pipes;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Atmos;

/// <summary>
///     vg13's atmos devices on vg13's pipe networks: a vent blows its pipe into the room up to its bound, a scrubber
///     draws carbon dioxide out of the room, a pump fills its output up to its target, a valve joins its two sides
///     once opened, a canister on a connector shares its air with the pipe, and the radio commands set them.
/// </summary>
public sealed class VgAtmosDeviceTest : InteractionTest
{
    private EntityCoordinates At(int x, int y) => MapData.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));

    private EntityUid Put(string proto, int x, int y, int dir)
    {
        var uid = SEntMan.SpawnEntity(proto, At(x, y));
        SEntMan.System<SharedTransformSystem>().SetLocalRotation(uid, VgPipes.ToAngle(dir));
        return uid;
    }

    [Test]
    public async Task DevicesWork()
    {
        for (var x = 1; x <= 4; x++)
        for (var y = 1; y <= 5; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);
        await AddAtmosphere();

        var nets = SEntMan.System<VgPipeNetSystem>();
        var devices = SEntMan.System<VgAtmosDeviceSystem>();
        var atmos = SEntMan.System<AtmosphereSystem>();
        EntityUid ventPipe = default, vent = default, scrubber = default, scrubPipe = default;
        EntityUid pumpIn = default, pump = default, pumpOut = default;
        EntityUid valveA = default, valve = default, valveB = default, connector = default, canister = default, canPipe = default;

        await Server.WaitPost(() =>
        {
            ventPipe = Put("VgAtmosPipe", 1, 1, VgPipes.East);
            vent = Put("VgAtmosVentPumpOn", 2, 1, VgPipes.West);
            scrubPipe = Put("VgAtmosPipe", 1, 2, VgPipes.East);
            scrubber = Put("VgAtmosScrubberOn", 2, 2, VgPipes.West);
            pumpIn = Put("VgAtmosPipe", 1, 3, VgPipes.East);
            pump = Put("VgAtmosPumpOn", 2, 3, VgPipes.East);
            pumpOut = Put("VgAtmosPipe", 3, 3, VgPipes.East);
            valveA = Put("VgAtmosPipe", 1, 4, VgPipes.East);
            valve = Put("VgAtmosValve", 2, 4, VgPipes.East);
            valveB = Put("VgAtmosPipe", 3, 4, VgPipes.East);
            connector = Put("VgAtmosConnector", 1, 5, VgPipes.East);
            canPipe = Put("VgAtmosPipe", 2, 5, VgPipes.East);
            canister = SEntMan.SpawnEntity("OxygenCanister", At(1, 5));
            SEntMan.System<SharedTransformSystem>().AnchorEntity(canister);
        });
        await RunTicks(5);

        float ventTile = 0, roomCo2 = 0;
        await Server.WaitPost(() =>
        {
            // Devices with no power still run here: the test map has no APC, so power them by hand.
            foreach (var uid in new[] { vent, scrubber, pump })
                SEntMan.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(uid);

            var ventLine = nets.Line(ventPipe)!;
            ventLine.Air.AdjustMoles(Gas.Oxygen, 50);
            ventLine.Air.Temperature = Atmospherics.T20C;
            SEntMan.GetComponent<VgVentPumpComponent>(vent).ExternalBound = 150;
            ventTile = atmos.GetContainingMixture(vent)!.Pressure;

            var room = atmos.GetContainingMixture(scrubber)!;
            room.AdjustMoles(Gas.CarbonDioxide, 5);
            roomCo2 = room.GetMoles(Gas.CarbonDioxide);

            var inLine = nets.Line(pumpIn)!;
            inLine.Air.AdjustMoles(Gas.Nitrogen, 100);
            inLine.Air.Temperature = Atmospherics.T20C;
            SEntMan.GetComponent<VgGasPumpComponent>(pump).Target = 300;

            Assert.That(nets.Net(valve, 0), Is.Not.SameAs(nets.Net(valve, 1)), "a shut valve keeps its sides apart");
            SEntMan.System<VgAtmosDeviceSystem>().ToggleValve((valve, SEntMan.GetComponent<VgValveComponent>(valve)));
        });
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(atmos.GetContainingMixture(vent)!.Pressure, Is.GreaterThan(ventTile + 1), "the vent blew into the room");
            var scrubbed = SEntMan.GetComponent<VgAtmosComponent>(scrubber).Air[0].GetMoles(Gas.CarbonDioxide) +
                           nets.Line(scrubPipe)!.Air.GetMoles(Gas.CarbonDioxide);
            Assert.That(scrubbed, Is.GreaterThan(0.1f), "the scrubber drew carbon dioxide");
            Assert.That(atmos.GetContainingMixture(scrubber)!.GetMoles(Gas.CarbonDioxide), Is.LessThan(roomCo2));
            var output = nets.Line(pumpOut)!.Air.Pressure;
            // vg13 counts the output port twice (its own volume plus the network's, which includes it), so on a short
            // pipe it overshoots its target.
            Assert.That(output, Is.GreaterThan(300f), "the pump filled its output past its target");
            Assert.That(nets.Net(valve, 0), Is.SameAs(nets.Net(valve, 1)), "an open valve joins its sides");
            Assert.That(nets.Line(canPipe)!.Air.GetMoles(Gas.Oxygen), Is.GreaterThan(1f), "the canister shares its air");
            Assert.That(SEntMan.GetComponent<VgAtmosComponent>(vent).IconState, Is.EqualTo("base"));
            Assert.That(SEntMan.GetComponent<VgAtmosComponent>(vent).Overlays, Is.EqualTo(new List<string> { "out" }));

            // vg13 radio commands, by id tag.
            SEntMan.GetComponent<Content.Shared._VG.Security.VgIdTagComponent>(pump).IdTag = "test_pump";
            devices.Send(pump, new Dictionary<string, string>
            {
                ["tag"] = "test_pump", ["command"] = "power", ["value"] = "0", ["type"] = "gas pump",
            });
            Assert.That(SEntMan.GetComponent<VgGasPumpComponent>(pump).On, Is.False);
            SEntMan.GetComponent<Content.Shared._VG.Security.VgIdTagComponent>(scrubber).IdTag = "test_scrubber";
            devices.Send(scrubber, new Dictionary<string, string> { ["tag"] = "test_scrubber", ["oxygen_scrub"] = "1" });
            Assert.That(SEntMan.GetComponent<VgScrubberComponent>(scrubber).Gases, Does.Contain(Gas.Oxygen));
        });
    }

    /// <summary>
    ///     A junction joins a pipe to heat-exchanging pipe, which no other pipe joins; out in vacuum the hot gas in it
    ///     radiates its heat away. A conditional valve opens while its centre port is over its threshold.
    /// </summary>
    [Test]
    public async Task HeatAndConditionalValves()
    {
        for (var x = 1; x <= 4; x++)
        for (var y = 1; y <= 3; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);

        var nets = SEntMan.System<VgPipeNetSystem>();
        EntityUid pipe = default, junction = default, hot = default, stray = default;
        EntityUid left = default, cvalve = default, centre = default, right = default;
        await Server.WaitPost(() =>
        {
            pipe = Put("VgAtmosPipe", 1, 1, VgPipes.East);
            junction = Put("VgAtmosHeatJunction", 2, 1, VgPipes.East);
            hot = Put("VgAtmosHeatPipe", 3, 1, VgPipes.East);
            stray = Put("VgAtmosPipe", 4, 1, VgPipes.East);
            // Its centre port is on its right: south, where a cap is.
            left = Put("VgAtmosPipe", 1, 3, VgPipes.East);
            cvalve = Put("VgAtmosConditionalValve", 2, 3, VgPipes.East);
            right = Put("VgAtmosPipe", 3, 3, VgPipes.East);
            centre = Put("VgAtmosPipeCap", 2, 2, VgPipes.North);
        });
        await RunTicks(5);

        float before = 0;
        await Server.WaitPost(() =>
        {
            Assert.That(nets.Line(pipe), Is.SameAs(nets.Line(hot)), "the junction joins pipe to heat-exchanging pipe");
            Assert.That(nets.Line(junction), Is.SameAs(nets.Line(hot)));
            Assert.That(nets.Line(stray), Is.Not.SameAs(nets.Line(hot)), "a pipe doesn't join heat-exchanging pipe");
            var air = nets.Line(hot)!.Air;
            air.AdjustMoles(Gas.Nitrogen, 20);
            air.Temperature = 1500;
            before = air.Temperature;

            var c = SEntMan.GetComponent<VgConditionalValveComponent>(cvalve);
            c.Enabled = true;
            c.Constant = 50;
            var cap = SEntMan.GetComponent<VgAtmosComponent>(centre).Air[0];
            cap.AdjustMoles(Gas.Nitrogen, 10);
            cap.Temperature = Atmospherics.T20C;
        });
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(nets.Line(hot)!.Air.Temperature, Is.LessThan(before - 10), "the hot pipe radiates in vacuum");
            Assert.That(SEntMan.GetComponent<VgAtmosComponent>(hot).Color, Is.Not.EqualTo(Color.White), "and glows");
            Assert.That(SEntMan.GetComponent<VgConditionalValveComponent>(cvalve).Open, "the valve opens over its threshold");
            Assert.That(nets.Net(cvalve, 0), Is.SameAs(nets.Net(cvalve, 2)), "joining its ends");
        });
    }
}