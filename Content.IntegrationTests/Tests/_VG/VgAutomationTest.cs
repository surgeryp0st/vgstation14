// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's atmospherics automations console: the burn chamber's keeps its fuel injector on below 400 K and off
///     above; vg13's exported code imports, runs (comparisons, sums, registers, pumps) and exports back the same.
/// </summary>
[TestFixture]
public sealed class VgAutomationTest
{
    private static void SetAir(IEntityManager entMan, EntityUid map, float temperature)
    {
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = 21.824779f;
        moles[(int) Gas.Nitrogen] = 82.10312f;
        entMan.System<AtmosphereSystem>().SetMapAtmosphere(map, false, new GasMixture(moles, temperature));
    }

    [Test]
    public async Task BurnChamberRunsItsInjector()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid console = default, injector = default;
        await server.WaitPost(() =>
        {
            SetAir(entMan, map.MapUid, Atmospherics.T20C);
            var sensor = entMan.SpawnEntity("AirSensor", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.EnsureComponent<VgIdTagComponent>(sensor).IdTag = "inc_sensor";
            entMan.EnsureComponent<VgGasSensorComponent>(sensor);
            injector = entMan.SpawnEntity("GasOutletInjector", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.EnsureComponent<VgIdTagComponent>(injector).IdTag = "inc_in";
            entMan.System<Content.Server.Atmos.Piping.Unary.EntitySystems.GasOutletInjectorSystem>()
                .VgSetPower(injector, entMan.GetComponent<GasOutletInjectorComponent>(injector), false);
            console = entMan.SpawnEntity("VgAutomationConsoleBurnChamber", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(console, false);
            entMan.GetComponent<VgAutomationConsoleComponent>(console).On = true;
        });
        await pair.RunSeconds(3);

        var comp = entMan.GetComponent<VgAutomationConsoleComponent>(console);
        Assert.That(comp.Automations, Has.Count.EqualTo(1));
        Assert.That(comp.Automations[0].Label, Is.EqualTo("Fuel Injector On"));
        Assert.That(entMan.GetComponent<GasOutletInjectorComponent>(injector).Enabled, Is.True, "on below 400 K");

        await server.WaitPost(() =>
        {
            SetAir(entMan, map.MapUid, 500f);
            foreach (var air in entMan.System<AtmosphereSystem>().GetAllMixtures(map.Grid, true))
            {
                if (!air.Immutable)
                    air.Temperature = 500f;
            }
        });
        await pair.RunSeconds(3);
        Assert.That(entMan.GetComponent<GasOutletInjectorComponent>(injector).Enabled, Is.False, "off above 400 K");

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13 export of: register 3 = 2 + 5; IF register 3 > 6 THEN gas pump "p1" on, pressure 300.</summary>
    private const string Code = """
        [{"type":"/datum/automation/set_register_data","label":"Sum","children":[{"type":"/datum/automation/static_value","value":3},{"type":"/datum/automation/sum","children":[{"type":"/datum/automation/static_value","value":2},{"type":"/datum/automation/static_value","value":5}]}]},
         {"type":"/datum/automation/if_statement","then":[{"type":"/datum/automation/set_gas_pump_power","pump":"p1","state":1},{"type":"/datum/automation/set_gas_pump_pressure","pump":"p1","pressure":300}],"condition":{"type":"/datum/automation/compare","children":[{"type":"/datum/automation/get_register_data","children":[{"type":"/datum/automation/static_value","value":3}]},{"type":"/datum/automation/static_value","value":6}],"cmp":"Greater Than"}},
         {"type":"/datum/automation/no_such_thing"}]
        """;

    [Test]
    public async Task ImportsRunsAndExportsVgCode()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var pump = entMan.SpawnEntity("GasPressurePump", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.EnsureComponent<VgIdTagComponent>(pump).IdTag = "p1";
            var pumpComp = entMan.GetComponent<GasPressurePumpComponent>(pump);
            pumpComp.Enabled = false;

            var console = entMan.SpawnEntity("VgAutomationConsole", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var comp = entMan.GetComponent<VgAutomationConsoleComponent>(console);
            var sys = entMan.System<VgAutomationSystem>();

            Assert.That(sys.Import(comp, "not json"), Is.False);
            Assert.That(sys.Import(comp, Code), Is.True);
            Assert.That(comp.Automations, Has.Count.EqualTo(2), "the unknown type is dropped");
            Assert.That(comp.Automations.Select(a => a.Id).Distinct().Count(), Is.EqualTo(2));

            sys.Run((console, comp));
            Assert.That(comp.Registers[2], Is.EqualTo(7f));
            Assert.That(pumpComp.Enabled, Is.True);
            Assert.That(pumpComp.TargetPressure, Is.EqualTo(300f));

            var exported = sys.Export(comp);
            var again = entMan.GetComponent<VgAutomationConsoleComponent>(
                entMan.SpawnEntity("VgAutomationConsole", new EntityCoordinates(map.Grid, 0.5f, 0.5f)));
            Assert.That(sys.Import(again, exported), Is.True);
            Assert.That(sys.Export(again), Is.EqualTo(exported));
            Assert.That(exported, Does.Contain("\"cmp\":\"Greater Than\""));
            Assert.That(exported, Does.Contain("\"label\":\"Sum\""));
        });

        await pair.CleanReturnAsync();
    }
}
