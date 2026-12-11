// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Atmos;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Monitor;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Atmos;

/// <summary>
///     vg13's air alarm: it sets its vents and scrubbers to filtering when it starts, panics them from its window once
///     unlocked (not while locked), turns red when the room's pressure falls into danger, heats a cold room towards
///     its target, and a new preset cycles the air.
/// </summary>
public sealed class VgAirAlarmTest : InteractionTest
{
    private EntityCoordinates At(int x, int y) => MapData.GridCoords.Offset(new Vector2(x + 0.5f, y + 0.5f));

    [Test]
    public async Task AlarmRunsTheRoom()
    {
        for (var x = 1; x <= 4; x++)
        for (var y = 1; y <= 3; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(At(x, y)), MapData.Grid);
        await AddAtmosphere();

        var atmos = SEntMan.System<AtmosphereSystem>();
        EntityUid alarm = default, vent = default, scrubber = default;
        await Server.WaitPost(() =>
        {
            vent = SEntMan.SpawnEntity("VgAtmosVentPump", At(1, 1));
            scrubber = SEntMan.SpawnEntity("VgAtmosScrubber", At(3, 1));
            alarm = SEntMan.SpawnEntity("VgAirAlarm", At(2, 2));
            // The test map has no APC.
            foreach (var uid in new[] { vent, scrubber, alarm })
                SEntMan.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(uid);
        });
        await RunSeconds(3);

        var comp = SEntMan.GetComponent<VgAirAlarmComponent>(alarm);
        var ventComp = SEntMan.GetComponent<VgVentPumpComponent>(vent);
        var scrubComp = SEntMan.GetComponent<VgScrubberComponent>(scrubber);
        Assert.Multiple(() =>
        {
            Assert.That(ventComp.On, Is.True, "filtering: the vent on");
            Assert.That(ventComp.ExternalBound, Is.EqualTo((Atmospherics.OneAtmosphere * 0.9f + Atmospherics.OneAtmosphere * 1.1f) / 2).Within(0.01f));
            Assert.That(scrubComp.On, Is.True, "filtering: the scrubber on");
            Assert.That(scrubComp.Gases, Is.EquivalentTo(new[] { Gas.CarbonDioxide, Gas.Plasma }));
            Assert.That(comp.DangerLevel, Is.EqualTo(0), "a normal room");
        });

        void Act(string action, params (string, string)[] args)
        {
            var dict = new Dictionary<string, string>();
            foreach (var (k, v) in args)
                dict[k] = v;
            var ev = new VgNanoActionEvent(SPlayer, action, dict);
            SEntMan.EventBus.RaiseLocalEvent(alarm, ref ev);
        }

        await Server.WaitPost(() => Act("mode", ("mode", "3")));
        Assert.That(scrubComp.Panic, Is.False, "locked: the window does nothing");

        await Server.WaitPost(() =>
        {
            SEntMan.System<VgAirAlarmSystem>().SetLocked((alarm, comp), false);
            Act("mode", ("mode", "3"));
        });
        Assert.Multiple(() =>
        {
            Assert.That(comp.Mode, Is.EqualTo(VgAirAlarmSystem.ModePanic));
            Assert.That(scrubComp.Panic, Is.True, "panic: the scrubber siphons");
            Assert.That(ventComp.On, Is.False, "panic: the vent off");
        });

        // A cold, thin room: danger, and the thermostat warms it.
        float before = 0;
        await Server.WaitPost(() =>
        {
            Act("mode", ("mode", "7"));
            foreach (var air in atmos.GetAllMixtures(MapData.Grid, true))
            {
                if (air.Immutable)
                    continue;
                air.Multiply(0.5f);
                air.Temperature = Atmospherics.T0C - 10;
            }
            before = Atmospherics.T0C - 10;
        });
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(comp.DangerLevel, Is.EqualTo(2), "half an atmosphere is a danger");
            Assert.That(SEntMan.System<AppearanceSystem>().TryGetData<AtmosAlarmType>(alarm, AtmosMonitorVisuals.AlarmType, out var look) && look == AtmosAlarmType.Danger);
            Assert.That(comp.Regulating, Is.EqualTo("heating"));
            Assert.That(atmos.GetContainingMixture(alarm)!.Temperature, Is.GreaterThan(before + 1), "the thermostat warms the room");
        });

        await Server.WaitPost(() => Act("preset", ("preset", "VgAirAlarmVacuum")));
        Assert.Multiple(() =>
        {
            Assert.That(comp.Preset.Id, Is.EqualTo("VgAirAlarmVacuum"));
            Assert.That(comp.Mode, Is.EqualTo(VgAirAlarmSystem.ModeCycle), "a new preset cycles the air");
            Assert.That(scrubComp.Panic, Is.True);
        });
    }
}
