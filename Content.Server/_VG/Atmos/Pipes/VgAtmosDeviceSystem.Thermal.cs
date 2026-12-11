using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared.Interaction;

namespace Content.Server._VG.Atmos.Pipes;

// vg13's freezer and heater (Freezer.dm): cold_sink and heat_reservoir process() and their windows.
public sealed partial class VgAtmosDeviceSystem
{
    private void InitializeThermal()
    {
        SubscribeLocalEvent<VgThermalMachineComponent, VgPipeProcessEvent>(OnThermalProcess);
        SubscribeLocalEvent<VgThermalMachineComponent, AnchorStateChangedEvent>((uid, c, _) => ThermalIcon((uid, c)));
        SubscribeLocalEvent<VgThermalMachineComponent, MapInitEvent>((uid, c, _) => ThermalIcon((uid, c)));
        SubscribeLocalEvent<VgThermalMachineComponent, ActivateInWorldEvent>(OpenUi);
        SubscribeLocalEvent<VgThermalMachineComponent, VgNanoDataEvent>(OnThermalData);
        SubscribeLocalEvent<VgThermalMachineComponent, VgNanoActionEvent>(OnThermalAction);
    }

    /// <summary>vg13 update_icon(): "_0" with no pipe, "_1" when on.</summary>
    private void ThermalIcon(Entity<VgThermalMachineComponent> ent)
    {
        var name = ent.Comp.Heater ? "heater" : "freezer";
        var connected = Transform(ent).Anchored && Atmos(ent).Links.Count > 0;
        SetIcon(ent, !connected ? $"{name}_0" : ent.Comp.On ? $"{name}_1" : name);
    }

    private void OnThermalProcess(Entity<VgThermalMachineComponent> ent, ref VgPipeProcessEvent args)
    {
        ThermalIcon(ent);
        var c = ent.Comp;
        var atmos = Atmos(ent);
        if (!c.On || atmos.Links.Count == 0)
            return;
        var air = atmos.Air[0];
        var airCapacity = Capacity(air);
        var combined = c.HeatCapacity + airCapacity;
        var old = air.Temperature;
        if (combined > 0 && (c.Heater ? air.Temperature < c.Target : air.Temperature > c.Target))
            air.Temperature = (c.Target * c.HeatCapacity + airCapacity * air.Temperature) / combined;
        if (MathF.Abs(old - air.Temperature) > 0.1f)
            _nets.Touch(ent, 0);
    }

    private void OnThermalData(Entity<VgThermalMachineComponent> ent, ref VgNanoDataEvent args)
    {
        var air = Atmos(ent).Air[0];
        var t = air.Temperature;
        args.Data = new
        {
            Heater = ent.Comp.Heater,
            On = ent.Comp.On,
            Temperature = MathF.Round(t, 2),
            // vg13: red when warm, black in between, blue when cold (the heater: red over T20C + 40).
            TempClass = ent.Comp.Heater
                ? t > Shared.Atmos.Atmospherics.T20C + 40 ? "bad" : "#ffffff"
                : t > Shared.Atmos.Atmospherics.T0C - 20 ? "bad" : t > Shared.Atmos.Atmospherics.T0C - 100 ? "#ffffff" : "#6c9bd6",
            Pressure = MathF.Round(air.Pressure, 2),
            Target = MathF.Round(ent.Comp.Target, 2),
        };
    }

    private void OnThermalAction(Entity<VgThermalMachineComponent> ent, ref VgNanoActionEvent args)
    {
        var c = ent.Comp;
        if (args.Action == "start")
            c.On = !c.On;
        else if (args.Action == "temp" && args.TryGetFloat("d", out var d) && float.IsFinite(d))
            c.Target = Math.Clamp(c.Target + Math.Clamp(d, -100, 100), c.MinTemperature, c.MaxTemperature);
        ThermalIcon(ent);
    }
}
