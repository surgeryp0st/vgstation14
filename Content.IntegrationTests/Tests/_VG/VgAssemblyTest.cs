using System.Linq;
using System.Numerics;
using Content.Server._VG.Assemblies;
using Content.Server._VG.Doors;
using Content.Server.Wires;
using Content.Shared._VG.Assemblies;
using Content.Shared._VG.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's assemblies (code/modules/assembly/) and their place on machine wires (datum/wires assemblies).</summary>
[TestFixture]
public sealed class VgAssemblyTest
{
    [Test]
    public async Task AssembliesPulseWires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid door = default, door2 = default, remote = default, onDoor = default, onOpen = default, timer = default;
        WiresSystem wires = default!;
        VgAssemblySystem assembly = default!;

        Wire Find(EntityUid uid, VgAirlockWire kind) => entMan.GetComponent<WiresComponent>(uid).WiresList
            .First(w => w.Action is VgAirlockWireAction a && a.Kind == kind);

        bool Bolted(EntityUid uid) => entMan.GetComponent<DoorBoltComponent>(uid).BoltsDown;

        await server.WaitPost(() =>
        {
            wires = entMan.System<WiresSystem>();
            assembly = entMan.System<VgAssemblySystem>();
            var power = entMan.System<SharedPowerReceiverSystem>();
            door = entMan.SpawnEntity("Airlock", map.GridCoords.Offset(new Vector2(1, 0)));
            door2 = entMan.SpawnEntity("Airlock", map.GridCoords.Offset(new Vector2(3, 0)));
            power.SetNeedsPower(door, false);
            power.SetNeedsPower(door2, false);
            remote = entMan.SpawnEntity("VgSignaler", map.GridCoords);
            onDoor = entMan.SpawnEntity("VgSignaler", map.GridCoords);
            onOpen = entMan.SpawnEntity("VgSignaler", map.GridCoords);
            timer = entMan.SpawnEntity("VgAssemblyTimer", map.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            // A signaler on the first door's bolt wire, listening on 145.7 code 30 like the remote.
            var attached = wires.VgAttach((door, entMan.EnsureComponent<VgWireAssembliesComponent>(door)),
                Find(door, VgAirlockWire.Bolts).Id, (onDoor, entMan.GetComponent<VgAssemblyComponent>(onDoor)));
            Assert.That(attached, "the signaler goes on the wire");
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(onDoor), "it sits inside the door");
            Assert.That(Bolted(door), Is.False);

            // The remote sends: the attached signaler pulses the bolt wire, which drops the bolts (vg13 pulse: bolts).
            assembly.Activate(remote);
            Assert.That(Bolted(door), "the remote signal pulsed the bolt wire");

            // A different code doesn't reach it. (Pulsing the bolt wire again with power would raise them.)
            entMan.GetComponent<VgSignalerComponent>(remote).Code = 31;
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 1.5)); // the signaler's 1 s cooldown

        await server.WaitAssertion(() =>
        {
            assembly.Activate(remote);
            Assert.That(Bolted(door), "another code leaves the door alone");

            // On Open: the second door's On Open wire carries a signaler on code 30, which the first door hears.
            entMan.GetComponent<VgSignalerComponent>(onDoor).Code = 42;
            entMan.GetComponent<VgSignalerComponent>(onOpen).Code = 42;
            wires.VgAttach((door2, entMan.EnsureComponent<VgWireAssembliesComponent>(door2)),
                Find(door2, VgAirlockWire.OnOpen).Id, (onOpen, entMan.GetComponent<VgAssemblyComponent>(onOpen)));
            entMan.System<SharedDoorSystem>().SetBoltsDown((door, entMan.GetComponent<DoorBoltComponent>(door)), false);
            Assert.That(Bolted(door), Is.False);
            Assert.That(entMan.System<SharedDoorSystem>().TryOpen(door2), "the second door opens");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Bolted(door), "opening the second door signalled the first door's bolt wire");

            // Detached, the signaler no longer pulses anything and comes out of the door.
            var detached = wires.VgDetach((door, entMan.GetComponent<VgWireAssembliesComponent>(door)), Find(door, VgAirlockWire.Bolts).Id);
            Assert.That(detached, Is.EqualTo(onDoor));
            Assert.That(entMan.GetComponent<VgAssemblyComponent>(onDoor).WiredTo, Is.Null);
            Assert.That(entMan.GetComponent<VgWireAssembliesComponent>(door).Attached, Is.Empty);

            // A timer: unsecured it does nothing; secured, set to 1 s and started, it pulses its wire at zero.
            var timerAsm = entMan.GetComponent<VgAssemblyComponent>(timer);
            Assert.That(timerAsm.Secured, Is.False, "vg13 timers start unsecured");
            Assert.That(assembly.Activate(timer), Is.False);
            Assert.That(entMan.GetComponent<VgAssemblyTimerComponent>(timer).Timing, Is.False, "an unsecured timer won't start");
            assembly.ToggleSecure((timer, timerAsm));
            entMan.GetComponent<VgAssemblyTimerComponent>(timer).Time = 1;
            wires.VgAttach((door, entMan.GetComponent<VgWireAssembliesComponent>(door)),
                Find(door, VgAirlockWire.Lights).Id, (timer, timerAsm));
            assembly.Activate(timer);
            Assert.That(entMan.GetComponent<VgAssemblyTimerComponent>(timer).Timing);
            Assert.That(entMan.GetComponent<DoorBoltComponent>(door).BoltLightsEnabled, "the bolt lights start on");
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5));

        await server.WaitAssertion(() =>
        {
            var t = entMan.GetComponent<VgAssemblyTimerComponent>(timer);
            Assert.That(entMan.GetComponent<DoorBoltComponent>(door).BoltLightsEnabled, Is.False, "the timer pulsed the lights wire");
            Assert.That(t.Timing, Is.False, "once, then it stops");
            Assert.That(t.Time, Is.EqualTo(t.DefaultTime), "and the time goes back to the default");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InfraredBeamTriggers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid emitter = default;
        VgAssemblySystem assembly = default!;

        await server.WaitPost(() =>
        {
            assembly = entMan.System<VgAssemblySystem>();
            emitter = entMan.SpawnEntity("VgInfraredEmitter", map.GridCoords);
            entMan.System<SharedTransformSystem>().AnchorEntity(emitter);
            entMan.GetComponent<VgInfraredComponent>(emitter).Direction = Direction.East;
            assembly.Activate(emitter);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var infra = entMan.GetComponent<VgInfraredComponent>(emitter);
            Assert.That(infra.On);
            Assert.That(infra.Beam, Is.Not.Empty, "the beam shines along the test grid");
            Assert.That(entMan.GetComponent<VgAssemblyComponent>(emitter).CooldownEnd,
                Is.LessThanOrEqualTo(server.Timing.CurTime + TimeSpan.FromSeconds(2)));
        });
        await pair.RunTicksSync((int) (server.Timing.TickRate * 2.5));

        TimeSpan before = default;
        await server.WaitPost(() =>
        {
            before = entMan.GetComponent<VgAssemblyComponent>(emitter).CooldownEnd;
            var beam = entMan.GetComponent<VgInfraredComponent>(emitter).Beam.Last();
            entMan.SpawnEntity("MobHuman", entMan.GetComponent<TransformComponent>(beam).Coordinates);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgAssemblyComponent>(emitter).CooldownEnd, Is.GreaterThan(before),
                "a mob in the beam set it off");
        });

        await pair.CleanReturnAsync();
    }
}
