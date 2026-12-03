#nullable enable
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using System;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 air control consoles (atmo_control.dm): a sensor reports its pressure and temperature (and the gases it
///     monitors); a tank control toggles its input injector and sets its rate, and toggles its output vent to siphon
///     against a pipe pressure limit.
/// </summary>
[TestFixture]
public sealed class VgAirControlTest
{
    [Test]
    public async Task ReadsSensorsAndRunsTheTank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid console = default, injector = default, vent = default;
        await server.WaitPost(() =>
        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.824779f;
            moles[(int) Gas.Nitrogen] = 82.10312f;
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, new GasMixture(moles, Atmospherics.T20C));

            EntityUid Tagged(string proto, string tag, float x)
            {
                var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, 0.5f));
                entMan.EnsureComponent<VgIdTagComponent>(uid).IdTag = tag;
                return uid;
            }
            var sensor = Tagged("AirSensor", "tank_sensor", 0.5f);
            entMan.AddComponent<VgGasSensorComponent>(sensor).Metrics = new() { "pressure", "temperature", "oxygen", "plasma" };
            injector = Tagged("GasOutletInjector", "tank_in", 1.5f);
            vent = Tagged("GasVentPump", "tank_out", 2.5f);
            console = entMan.SpawnEntity("VgLargeTankControl", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            var comp = entMan.GetComponent<VgAirControlComponent>(console);
            comp.Sensors.Add(new VgAirControlSensor { Tag = "tank_sensor", Name = "Tank" });
            comp.Sensors.Add(new VgAirControlSensor { Tag = "nowhere", Name = "Lost" });
            comp.InputTag = "tank_in";
            comp.OutputTag = "tank_out";
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgAirControlSystem>();
            var comp = entMan.GetComponent<VgAirControlComponent>(console);

            var reading = sys.Read(comp.Sensors[0]);
            Assert.That(reading.Found, Is.True);
            Assert.That(reading.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(1f));
            Assert.That(reading.Temperature, Is.EqualTo(Atmospherics.T20C).Within(0.1f));
            // It monitors oxygen and plasma: only oxygen is there to show.
            Assert.That(reading.Gases, Has.Count.EqualTo(1));
            Assert.That(reading.Gases[0].Gas, Is.EqualTo("O2"));
            Assert.That(reading.Gases[0].Percent, Is.EqualTo(21f).Within(0.1f));
            Assert.That(sys.Read(comp.Sensors[1]).Found, Is.False);

            var injectorComp = entMan.GetComponent<GasOutletInjectorComponent>(injector);
            var wasOn = injectorComp.Enabled;
            sys.Command((console, comp), "in_toggle_injector");
            Assert.That(injectorComp.Enabled, Is.EqualTo(!wasOn));
            sys.Command((console, comp), "in_set_rate", 100f);
            Assert.That(injectorComp.TransferRate, Is.EqualTo(100f));

            var ventComp = entMan.GetComponent<GasVentPumpComponent>(vent);
            ventComp.Enabled = false;
            sys.Command((console, comp), "out_toggle_power");
            Assert.That(ventComp.Enabled, Is.True);
            Assert.That(ventComp.PumpDirection, Is.EqualTo(VentPumpDirection.Siphoning));
            Assert.That(ventComp.PressureChecks, Is.EqualTo(VentPressureBound.InternalBound));
            sys.Command((console, comp), "out_set_pressure", 1000000f);
            Assert.That(comp.PressureSetting, Is.EqualTo(Atmospherics.OneAtmosphere * 50f).Within(0.01f));
            // SS14's vent caps its bounds at its own maximum.
            Assert.That(ventComp.InternalPressureBound,
                Is.EqualTo(MathF.Min(Atmospherics.OneAtmosphere * 50f, ventComp.MaxPressure)).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }
}
