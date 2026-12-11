using Content.Server.Atmos.EntitySystems;
using System.Globalization;
using Content.Server._VG.Atmos.Pipes;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared._VG.Atmos.Pipes;
using Robust.Server.GameObjects;

namespace Content.Server._VG.Atmos;

/// <summary>vg13 general air control and large tank control consoles. See <see cref="VgAirControlComponent"/>.</summary>
public sealed class VgAirControlSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private VgAtmosDeviceSystem _devices = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgMeterSystem _meters = default!;

    /// <summary>vg13 machinery tick: open consoles refresh.</summary>
    private const float TickTime = 2f;

    /// <summary>vg13's noteworthy gases (XGM_gases.dm) that SS14 has, in vg13's order, with their short names.</summary>
    private static readonly (string Id, Gas Gas, string Short)[] NoteworthyGases =
    {
        ("oxygen", Gas.Oxygen, "O2"),
        ("nitrogen", Gas.Nitrogen, "N2"),
        ("carbon_dioxide", Gas.CarbonDioxide, "CO2"),
        ("plasma", Gas.Plasma, "Plasma"),
        ("sleeping_agent", Gas.NitrousOxide, "N2O"),
    };

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirControlComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgAirControlComponent, VgAirControlMessage>(OnMessage);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < TickTime)
            return;
        _accumulator -= TickTime;

        var query = EntityQueryEnumerator<VgAirControlComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, VgAirControlUiKey.Key))
                UpdateUi((uid, comp));
        }
    }

    private EntityUid? Tagged<T>(string tag) where T : IComponent
    {
        if (tag.Length == 0)
            return null;
        var query = EntityQueryEnumerator<VgIdTagComponent, T>();
        while (query.MoveNext(out var uid, out var idTag, out _))
        {
            if (idTag.IdTag == tag)
                return uid;
        }
        return null;
    }

    /// <summary>vg13 air_sensor / meter process(): what the sensor with this id_tag reports, or null if there's none.</summary>
    public VgAirSensorReading Read(VgAirControlSensor sensor)
    {
        if (Tagged<VgGasSensorComponent>(sensor.Tag) is not { } uid)
            return new VgAirSensorReading(sensor.Name, false, null, null, new());

        var metrics = Comp<VgGasSensorComponent>(uid).Metrics;
        var air = TryComp<VgMeterComponent>(uid, out var meter)
            ? _meters.Air((uid, meter))
            : _atmos.GetContainingMixture(uid, excite: false);
        var pressure = air?.Pressure ?? 0f;
        var temperature = air?.Temperature ?? 0f;
        var total = air?.TotalMoles ?? 0f;

        var gases = new List<VgGasPercent>();
        foreach (var (id, gas, shortName) in NoteworthyGases)
        {
            if (!metrics.Contains(id) || air == null || total <= 0f)
                continue;
            var percent = MathF.Round(100f * air.GetMoles(gas) / total * 10f) / 10f;
            if (percent != 0f)
                gases.Add(new VgGasPercent(shortName, percent));
        }

        // vg13 shows the temperature only if it isn't zero.
        return new VgAirSensorReading(sensor.Name, true,
            metrics.Contains("pressure") ? MathF.Round(pressure * 10f) / 10f : null,
            metrics.Contains("temperature") && temperature != 0f ? MathF.Round(temperature * 10f) / 10f : null,
            gases);
    }

    /// <summary>
    ///     vg13 sensor_information[tag][field] as an automations console reads it: pressure and temperature (to 0.1)
    ///     or a gas's share in percent (to 0.1), from the sensor with that id_tag on the grid; a gas the sensor
    ///     doesn't watch reads 0, and null is a sensor or reading that isn't there.
    /// </summary>
    public float? SensorValue(EntityUid? grid, string tag, string field)
    {
        if (tag.Length == 0)
            return null;
        EntityUid? found = null;
        var query = EntityQueryEnumerator<VgIdTagComponent, VgGasSensorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var idTag, out _, out var xform))
        {
            if (idTag.IdTag == tag && xform.GridUid == grid)
            {
                found = uid;
                break;
            }
        }
        if (found is not { } sensor)
            return null;

        var metrics = Comp<VgGasSensorComponent>(sensor).Metrics;
        var air = TryComp<VgMeterComponent>(sensor, out var meter)
            ? _meters.Air((sensor, meter))
            : _atmos.GetContainingMixture(sensor, excite: false);
        if (air == null)
            return null;
        switch (field)
        {
            case "pressure":
                return metrics.Contains("pressure") ? MathF.Round(air.Pressure * 10f) / 10f : null;
            case "temperature":
                return metrics.Contains("temperature") ? MathF.Round(air.Temperature * 10f) / 10f : null;
        }
        foreach (var (id, gas, _) in NoteworthyGases)
        {
            if (id != field)
                continue;
            if (!metrics.Contains(id) || air.TotalMoles <= 0f)
                return 0f;
            return MathF.Round(100f * air.GetMoles(gas) / air.TotalMoles * 10f) / 10f;
        }
        return null;
    }

    /// <summary>The vg13 device with this id_tag on the console's grid.</summary>
    private EntityUid? Device<T>(EntityUid console, string tag) where T : IComponent
    {
        if (tag.Length == 0)
            return null;
        var grid = Transform(console).GridUid;
        var query = EntityQueryEnumerator<VgIdTagComponent, T, TransformComponent>();
        while (query.MoveNext(out var uid, out var idTag, out _, out var xform))
        {
            if (idTag.IdTag == tag && xform.GridUid == grid)
                return uid;
        }
        return null;
    }

    /// <summary>vg13 input_info: the input injector's (or vent's) status.</summary>
    private VgAirControlDevice Input(Entity<VgAirControlComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.InputTag.Length == 0)
            return new VgAirControlDevice(false, false, false, 0f);
        if (Device<VgInjectorComponent>(ent, comp.InputTag) is { } injector)
        {
            var c = Comp<VgInjectorComponent>(injector);
            return new VgAirControlDevice(true, true, c.On, c.VolumeRate);
        }
        if (Device<VgVentPumpComponent>(ent, comp.InputTag) is { } vent)
            return new VgAirControlDevice(true, true, Comp<VgVentPumpComponent>(vent).On, 0f);
        return new VgAirControlDevice(true, false, false, 0f);
    }

    /// <summary>vg13 output_info: the output vent's status.</summary>
    private VgAirControlDevice Output(Entity<VgAirControlComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.OutputTag.Length == 0)
            return new VgAirControlDevice(false, false, false, 0f);
        if (Device<VgVentPumpComponent>(ent, comp.OutputTag) is { } vent)
        {
            var c = Comp<VgVentPumpComponent>(vent);
            return new VgAirControlDevice(true, true, c.On, c.InternalBound);
        }
        return new VgAirControlDevice(true, false, false, 0f);
    }

    private void UpdateUi(Entity<VgAirControlComponent> ent)
    {
        var comp = ent.Comp;
        var readings = new List<VgAirSensorReading>();
        foreach (var sensor in comp.Sensors)
        {
            readings.Add(Read(sensor));
        }
        _ui.SetUiState(ent.Owner, VgAirControlUiKey.Key,
            new VgAirControlState(readings, comp.TankControl, Input(ent), Output(ent)));
    }

    private void OnMessage(Entity<VgAirControlComponent> ent, ref VgAirControlMessage args)
    {
        if (!ent.Comp.TankControl || !_power.IsPowered(ent.Owner))
            return;
        Command(ent, args.Command, args.Value);
    }

    /// <summary>vg13 large_tank_control Topic(): radio commands to the input and output devices.</summary>
    public void Command(Entity<VgAirControlComponent> ent, string command, float value = 0f)
    {
        var comp = ent.Comp;
        var data = new Dictionary<string, string>();
        switch (command)
        {
            case "in_toggle_injector":
                data["tag"] = comp.InputTag;
                data["power_toggle"] = "1";
                break;
            case "in_set_rate":
                data["tag"] = comp.InputTag;
                data["set_volume_rate"] = Math.Max(value, 0f).ToString(CultureInfo.InvariantCulture);
                break;
            case "out_toggle_power":
                // vg13: vents need to be set to siphon, checking only their pipe-side bound.
                data["tag"] = comp.OutputTag;
                data["power_toggle"] = "1";
                data["direction"] = "0";
                data["checks"] = "2";
                break;
            case "out_set_pressure":
                comp.PressureSetting = Math.Clamp(value, 0f, Atmospherics.OneAtmosphere * 50f);
                data["tag"] = comp.OutputTag;
                data["set_internal_pressure"] = comp.PressureSetting.ToString(CultureInfo.InvariantCulture);
                break;
            default:
                return;
        }
        _devices.Send(ent, data);
        UpdateUi(ent);
    }
}
