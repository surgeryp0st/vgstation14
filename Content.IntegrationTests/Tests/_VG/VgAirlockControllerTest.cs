#nullable enable
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server._VG.Doors;
using Content.Shared._VG.Doors;
using Content.Shared._VG.Security;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 airlock controllers (airlock_program.dm): cycling reads the sensors, runs the chamber vents to the far
///     side's pressure and, once there, closes the near door and opens the far one (bolting both, as the simple
///     controller is secure); a sensor's button cycles its master; abort sets the vents filling to one atmosphere.
/// </summary>
[TestFixture]
public sealed class VgAirlockControllerTest
{
    [Test]
    public async Task CyclesTheAirlock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid exterior = default, interior = default, controller = default, sensor = default, vent = default;
        await server.WaitPost(() =>
        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.824779f;
            moles[(int) Gas.Nitrogen] = 82.10312f;
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, new GasMixture(moles, Atmospherics.T20C));

            var power = entMan.System<SharedPowerReceiverSystem>();
            EntityUid Tagged(string proto, string tag, float x, float y)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, y));
                entMan.EnsureComponent<VgIdTagComponent>(uid).IdTag = tag;
                return uid;
            }
            exterior = Tagged("VgAirlock", "ext", 0.5f, 0.5f);
            interior = Tagged("VgAirlock", "int", 3.5f, 0.5f);
            Tagged("VgAirlockSensor", "chamber_sensor", 1.5f, 0.5f);
            Tagged("VgAirlockSensor", "ext_sensor", -0.5f, 0.5f);
            Tagged("VgAirlockSensor", "int_sensor", 4.5f, 0.5f);
            sensor = Tagged("VgAirlockSensor", "int_button", 4.5f, 1.5f);
            var sensorComp = entMan.GetComponent<VgAirlockSensorComponent>(sensor);
            sensorComp.MasterTag = "control";
            sensorComp.Command = "cycle_exterior";
            power.SetNeedsPower(sensor, false);
            vent = Tagged("VgAtmosDualPortVentHighVolume", "pump", 2.5f, 0.5f);
            entMan.GetComponent<VgDualPortVentComponent>(vent).On = false;

            controller = entMan.SpawnEntity("VgAirlockController", new EntityCoordinates(map.Grid, 1.5f, 1.5f));
            var comp = entMan.GetComponent<VgAirlockControllerComponent>(controller);
            comp.IdTag = "control";
            comp.ExteriorTag = "ext";
            comp.InteriorTag = "int";
            comp.PumpTag = "pump";
            comp.ChamberSensorTag = "chamber_sensor";
            comp.ExteriorSensorTag = "ext_sensor";
            comp.InteriorSensorTag = "int_sensor";
            power.SetNeedsPower(controller, false);
        });
        await pair.RunTicksSync(5);

        var sys = entMan.System<VgAirlockControllerSystem>();
        Entity<VgAirlockControllerComponent> Controller() => (controller, entMan.GetComponent<VgAirlockControllerComponent>(controller));

        await server.WaitAssertion(() =>
        {
            Assert.That(sys.SensorPressure(sensor), Is.EqualTo(Atmospherics.OneAtmosphere).Within(1f));
            sys.Command(Controller(), "cycle_int");
        });
        // A controller tick to read the sensors and run the program, then the door's own time to open.
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Controller().Comp.State, Is.EqualTo(VgAirlockState.Wait));
            Assert.That(entMan.GetComponent<DoorComponent>(interior).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(exterior).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(interior).BoltsDown, Is.True);
            Assert.That(entMan.GetComponent<DoorBoltComponent>(exterior).BoltsDown, Is.True);
            Assert.That(entMan.GetComponent<VgDualPortVentComponent>(vent).On, Is.False, "the pump stops once cycled");

            sys.Press((sensor, entMan.GetComponent<VgAirlockSensorComponent>(sensor)));
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(exterior).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(interior).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(interior).BoltsDown, Is.True);

            sys.Command(Controller(), "abort");
            var pump = entMan.GetComponent<VgDualPortVentComponent>(vent);
            // Abort runs the program at once: the chamber's already at pressure, so the pump is on and off again.
            Assert.That(pump.Release, Is.True);
            Assert.That(pump.ExternalBound, Is.EqualTo(Atmospherics.OneAtmosphere).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }
}
