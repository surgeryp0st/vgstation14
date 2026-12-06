using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Server.GameObjects;

namespace Content.Server._VG.Atmos;

/// <summary>vg13 general air control and large tank control consoles. See <see cref="VgAirControlComponent"/>.</summary>
public sealed class VgAirControlSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GasOutletInjectorSystem _injectors = default!;
    [Dependency] private GasVentPumpSystem _vents = default!;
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

    private VgAirControlDevice Input(VgAirControlComponent comp)
    {
        if (comp.InputTag.Length == 0)
            return new VgAirControlDevice(false, false, false, 0f);
        if (Tagged<GasOutletInjectorComponent>(comp.InputTag) is { } injector)
        {
            var c = Comp<GasOutletInjectorComponent>(injector);
            return new VgAirControlDevice(true, true, c.Enabled, c.TransferRate);
        }
        if (Tagged<GasVentPumpComponent>(comp.InputTag) is { } vent)
            return new VgAirControlDevice(true, true, Comp<GasVentPumpComponent>(vent).Enabled, 0f);
        return new VgAirControlDevice(true, false, false, 0f);
    }

    private VgAirControlDevice Output(VgAirControlComponent comp)
    {
        if (comp.OutputTag.Length == 0)
            return new VgAirControlDevice(false, false, false, 0f);
        if (Tagged<GasVentPumpComponent>(comp.OutputTag) is { } vent)
        {
            var c = Comp<GasVentPumpComponent>(vent);
            return new VgAirControlDevice(true, true, c.Enabled, c.InternalPressureBound);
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
            new VgAirControlState(readings, comp.TankControl, Input(comp), Output(comp)));
    }

    private void OnMessage(Entity<VgAirControlComponent> ent, ref VgAirControlMessage args)
    {
        if (!ent.Comp.TankControl || !_power.IsPowered(ent.Owner))
            return;
        Command(ent, args.Command, args.Value);
    }

    /// <summary>vg13 large_tank_control Topic().</summary>
    public void Command(Entity<VgAirControlComponent> ent, string command, float value = 0f)
    {
        var comp = ent.Comp;
        switch (command)
        {
            case "in_toggle_injector":
                if (Tagged<GasOutletInjectorComponent>(comp.InputTag) is { } injector)
                {
                    _injectors.VgToggle(injector, Comp<GasOutletInjectorComponent>(injector));
                }
                else if (Tagged<GasVentPumpComponent>(comp.InputTag) is { } vent)
                {
                    var c = Comp<GasVentPumpComponent>(vent);
                    _vents.VgCommand(vent, c, !c.Enabled);
                }
                break;
            case "in_set_rate":
                if (Tagged<GasOutletInjectorComponent>(comp.InputTag) is { } rated)
                    _injectors.VgSetRate(Comp<GasOutletInjectorComponent>(rated), value);
                break;
            case "out_toggle_power":
                // vg13: the output vent is set to siphon, checking only its pipe-side bound.
                if (Tagged<GasVentPumpComponent>(comp.OutputTag) is { } output)
                {
                    var c = Comp<GasVentPumpComponent>(output);
                    _vents.VgCommand(output, c, !c.Enabled, release: false, checks: VentPressureBound.InternalBound);
                }
                break;
            case "out_set_pressure":
                comp.PressureSetting = Math.Clamp(value, 0f, Atmospherics.OneAtmosphere * 50f);
                if (Tagged<GasVentPumpComponent>(comp.OutputTag) is { } bounded)
                    _vents.VgCommand(bounded, Comp<GasVentPumpComponent>(bounded), null, internalPressure: comp.PressureSetting);
                break;
        }
        UpdateUi(ent);
    }
}
