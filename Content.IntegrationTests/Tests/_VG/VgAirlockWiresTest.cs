using System.Linq;
using Content.Server._VG.Doors;
using Content.Server.Power.EntitySystems;
using Content.Server.Wires;
using Content.Shared._VG.Doors;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's 13 airlock wires (code/datums/wires/airlock.dm) in SS14's wire window.</summary>
[TestFixture]
public sealed class VgAirlockWiresTest
{
    [Test]
    public async Task AirlockWiresFollowVg13()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid door = default, user = default;
        VgAirlockComponent vg = default!;
        WiresComponent wires = default!;
        VgAirlockSystem system = default!;
        PowerReceiverSystem receiver = default!;
        SharedDoorSystem doors = default!;

        Wire Find(VgAirlockWire kind, int nth = 0) => wires.WiresList
            .Where(w => w.Action is VgAirlockWireAction a && a.Kind == kind).ElementAt(nth);

        // As WiresSystem does it: the action, then the wire's state.
        void Cut(Wire wire)
        {
            if (wire.Action!.Cut(user, wire))
                wire.IsCut = true;
        }

        void Mend(Wire wire)
        {
            if (wire.Action!.Mend(user, wire))
                wire.IsCut = false;
        }

        void Pulse(Wire wire) => wire.Action!.Pulse(user, wire);

        StatusLightState? Light(VgAirlockWire kind) => Find(kind).Action!.GetStatusLightData(Find(kind))?.State;

        bool Powered() => receiver.IsPowered(door);

        await server.WaitPost(() =>
        {
            system = entMan.System<VgAirlockSystem>();
            receiver = entMan.System<PowerReceiverSystem>();
            doors = entMan.System<SharedDoorSystem>();
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            door = entMan.SpawnEntity("AirlockEngineeringLocked", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            entMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>().SetNeedsPower(door, false);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            vg = entMan.GetComponent<VgAirlockComponent>(door);
            wires = entMan.GetComponent<WiresComponent>(door);

            Assert.That(wires.LayoutId.Id, Is.EqualTo("VgAirlockEngineering"), "an engineering airlock gets vg13's wires, in its own layout");
            Assert.That(wires.WiresList, Has.Count.EqualTo(13), "vg13's 13 airlock wires");
            Assert.That(wires.WiresList.Select(w => w.Color).Distinct().Count(), Is.EqualTo(13), "each its own colour");
            Assert.That(Powered(), "the door starts powered");
            Assert.That(Light(VgAirlockWire.MainPower), Is.EqualTo(StatusLightState.On), "the test light is on");
            Assert.That(Light(VgAirlockWire.Bolts), Is.EqualTo(StatusLightState.Off), "the bolts look up");
            Assert.That(Light(VgAirlockWire.Lights), Is.EqualTo(StatusLightState.On), "the bolt lights are on");
            Assert.That(Light(VgAirlockWire.AiControl), Is.EqualTo(StatusLightState.On), "AI control allowed");
            Assert.That(Light(VgAirlockWire.Safety), Is.EqualTo(StatusLightState.Off), "no 'Check Wiring'");
            Assert.That(Light(VgAirlockWire.Speed), Is.EqualTo(StatusLightState.Off), "no 'Check Timing Mechanism'");

            var airlock = entMan.GetComponent<AirlockComponent>(door);
            Assert.That(airlock.AutoCloseDelay * airlock.AutoCloseDelayModifier, Is.EqualTo(TimeSpan.FromSeconds(15)), "vg13 closes itself after 15 s");

            // Main power: cutting one drops power; backup power comes in 10 seconds later.
            Cut(Find(VgAirlockWire.MainPower));
        });
        await pair.RunTicksSync(5); // SS14's power system applies it on its tick
        await server.WaitAssertion(() =>
        {
            Assert.That(Powered(), Is.False, "main power cut");
            Assert.That(Light(VgAirlockWire.MainPower), Is.EqualTo(StatusLightState.Off), "the test light is off");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 11));

        await server.WaitAssertion(() =>
        {
            Assert.That(Powered(), "backup power took over after 10 seconds");

            // Backup power cut too: no power until it's mended.
            Cut(Find(VgAirlockWire.BackupPower, 1));
            Assert.That(VgAirlockSystem.PowerSystemsOn(vg), Is.False, "main and backup power both cut");
            Mend(Find(VgAirlockWire.BackupPower, 1));
            Assert.That(VgAirlockSystem.PowerSystemsOn(vg), "backup power is back as soon as it's mended");
            Mend(Find(VgAirlockWire.MainPower));
            Assert.That(vg.MainPowerLost, Is.Zero, "main power is back as soon as both wires are whole");

            // A pulse trips the breaker: off for 10 seconds.
            Pulse(Find(VgAirlockWire.MainPower, 1));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(Powered(), Is.False, "the breaker tripped"));
        await pair.RunTicksSync((int) (server.Timing.TickRate * 11));

        await server.WaitAssertion(() =>
        {
            Assert.That(Powered(), "backup power after 10 seconds");
            vg.MainPowerLost = 0;

            // Bolts: a pulse drops them, another raises them while powered.
            var bolts = entMan.GetComponent<DoorBoltComponent>(door);
            Pulse(Find(VgAirlockWire.Bolts));
            Assert.That(bolts.BoltsDown, "pulsed: bolts down");
            Assert.That(Light(VgAirlockWire.Bolts), Is.EqualTo(StatusLightState.On), "the door bolts have fallen");
            Pulse(Find(VgAirlockWire.Bolts));
            Assert.That(bolts.BoltsDown, Is.False, "pulsed again: bolts up");

            // Cut: bolts drop, and mending doesn't raise them.
            Cut(Find(VgAirlockWire.Bolts));
            Assert.That(bolts.BoltsDown, "cut: bolts down");
            Mend(Find(VgAirlockWire.Bolts));
            Assert.That(bolts.BoltsDown, "mending doesn't raise them");
            Pulse(Find(VgAirlockWire.Bolts));
            Assert.That(bolts.BoltsDown, Is.False);

            // Open: needs no ID only when the ID wire is cut.
            var doorComp = entMan.GetComponent<DoorComponent>(door);
            Pulse(Find(VgAirlockWire.Open));
            Assert.That(doorComp.State, Is.EqualTo(DoorState.Closed), "an access-locked door doesn't open to the Open wire");
            Cut(Find(VgAirlockWire.IdScan));
            Assert.That(entMan.GetComponent<AccessReaderComponent>(door).Enabled, Is.False, "ID Scan cut: no ID needed");
            Pulse(Find(VgAirlockWire.Open));
            Assert.That(doorComp.State, Is.EqualTo(DoorState.Opening), "the Open wire opens it with the ID scanner cut");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2));

        await server.WaitAssertion(() =>
        {
            var doorComp = entMan.GetComponent<DoorComponent>(door);
            Assert.That(doorComp.State, Is.EqualTo(DoorState.Open));

            // Bolts cut: it can't close.
            Cut(Find(VgAirlockWire.Bolts));
            var bolts = entMan.GetComponent<DoorBoltComponent>(door);
            entMan.System<SharedDoorSystem>().SetBoltsDown((door, bolts), false);
            Assert.That(doors.TryClose(door), Is.False, "a cut Bolts wire keeps it from closing");
            Mend(Find(VgAirlockWire.Bolts));
            Assert.That(doors.TryClose(door), "it closes again");
            Mend(Find(VgAirlockWire.IdScan));
            Assert.That(entMan.GetComponent<AccessReaderComponent>(door).Enabled, "ID Scan mended");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));

            // Open cut: it won't open.
            Cut(Find(VgAirlockWire.Open));
            Assert.That(doors.TryOpen(door), Is.False, "a cut Open wire keeps it shut");
            Mend(Find(VgAirlockWire.Open));

            // Electrify: cut until mended, pulse for 30 seconds.
            var electrified = entMan.GetComponent<ElectrifiedComponent>(door);
            Cut(Find(VgAirlockWire.Electrify));
            Assert.That(electrified.Enabled, "cut: electrified");
            Assert.That(system.Shock((door, vg), user, 100), "an electrified, powered door shocks");
            Mend(Find(VgAirlockWire.Electrify));
            Assert.That(electrified.Enabled, Is.False, "mended: not electrified");
            Pulse(Find(VgAirlockWire.Electrify));
            Assert.That(electrified.Enabled, "pulsed: electrified");
            Assert.That(vg.ElectrifiedUntil - server.Timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(30)).Within(TimeSpan.FromSeconds(0.1)));

            // Safety: cut turns it off, 'Check Wiring' comes on.
            var airlock = entMan.GetComponent<AirlockComponent>(door);
            Cut(Find(VgAirlockWire.Safety));
            Assert.That(airlock.Safety, Is.False);
            Assert.That(Light(VgAirlockWire.Safety), Is.EqualTo(StatusLightState.On), "the 'Check Wiring' light is on");
            Mend(Find(VgAirlockWire.Safety));
            Assert.That(airlock.Safety);

            // Speed: pulse toggles the timing (2 s), cut stops it closing by itself.
            Pulse(Find(VgAirlockWire.Speed));
            Assert.That(vg.NormalSpeed, Is.False);
            Assert.That(airlock.AutoCloseDelay * airlock.AutoCloseDelayModifier, Is.EqualTo(TimeSpan.FromSeconds(2)).Within(TimeSpan.FromMilliseconds(1)));
            Assert.That(Light(VgAirlockWire.Speed), Is.EqualTo(StatusLightState.On), "the 'Check Timing Mechanism' light is on");
            Cut(Find(VgAirlockWire.Speed));
            Assert.That(vg.AutoCloseCut);
            Mend(Find(VgAirlockWire.Speed));
            Assert.That(vg.AutoCloseCut, Is.False);

            // Lights.
            var bolts = entMan.GetComponent<DoorBoltComponent>(door);
            Cut(Find(VgAirlockWire.Lights));
            Assert.That(bolts.BoltLightsEnabled, Is.False);
            Mend(Find(VgAirlockWire.Lights));
            Pulse(Find(VgAirlockWire.Lights));
            Assert.That(bolts.BoltLightsEnabled, Is.False, "a pulse toggles the bolt lights");

            // AI control: cut until mended; a pulse turns it off for a second.
            var ai = entMan.GetComponent<StationAiWhitelistComponent>(door);
            Cut(Find(VgAirlockWire.AiControl));
            Assert.That(ai.Enabled, Is.False);
            Mend(Find(VgAirlockWire.AiControl));
            Assert.That(ai.Enabled);
            Pulse(Find(VgAirlockWire.AiControl));
            Assert.That(ai.Enabled, Is.False, "pulsed: AI control off");

            Assert.DoesNotThrow(() => Pulse(Find(VgAirlockWire.OnOpen)), "On Open just whirrs");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StationAiWhitelistComponent>(door).Enabled, "AI control is back a second later");
        });

        await pair.CleanReturnAsync();
    }
}
