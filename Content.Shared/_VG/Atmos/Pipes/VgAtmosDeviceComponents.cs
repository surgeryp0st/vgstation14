using Content.Shared.Atmos;

namespace Content.Shared._VG.Atmos.Pipes;

// vg13's atmos devices (ATMOSPHERICS/components). Their numbers and settings; VgAtmosDeviceSystem runs them on vg13's
// pipe networks. Signals are vg13's radio commands (VgAtmosSignalEvent), sent to a device's id tag.

/// <summary>vg13 unary/vent_pump: blows its pipe's air into the room up to a bound, or siphons the room.</summary>
[RegisterComponent]
public sealed partial class VgVentPumpComponent : Component
{
    [DataField]
    public bool On;

    /// <summary>vg13 pump_direction: 1 blows (pipe to room), 0 siphons.</summary>
    [DataField]
    public bool Release = true;

    [DataField]
    public float ExternalBound = Atmospherics.OneAtmosphere;

    [DataField]
    public float InternalBound;

    /// <summary>vg13 pressure_checks: 1 the external bound, 2 the internal one.</summary>
    [DataField]
    public int Checks = 1;

    [DataField]
    public bool Welded;

    /// <summary>vg13 hibernate: a blowing vent with nothing to do rests 5 to 10 s.</summary>
    public TimeSpan Hibernate;
}

/// <summary>vg13 binary/dp_vent_pump: blows from port 1 or siphons into port 2.</summary>
[RegisterComponent]
public sealed partial class VgDualPortVentComponent : Component
{
    [DataField]
    public bool On;

    [DataField]
    public bool Release = true;

    [DataField]
    public float ExternalBound = Atmospherics.OneAtmosphere;

    /// <summary>vg13 input_pressure_min: port 1 isn't drawn below it (checks 2).</summary>
    [DataField]
    public float InputMin;

    /// <summary>vg13 output_pressure_max: port 2 isn't filled above it (checks 2).</summary>
    [DataField]
    public float OutputMax;

    [DataField]
    public int Checks = 1;
}

/// <summary>vg13 unary/vent_scrubber: draws the gases it's set to out of the room, or siphons it all.</summary>
[RegisterComponent]
public sealed partial class VgScrubberComponent : Component
{
    [DataField]
    public bool On;

    /// <summary>vg13 scrubbing: 0 siphons everything.</summary>
    [DataField]
    public bool Scrubbing = true;

    [DataField]
    public HashSet<Gas> Gases = [Gas.CarbonDioxide, Gas.Plasma];

    [DataField]
    public float VolumeRate = 1000f;

    [DataField]
    public bool Panic;

    [DataField]
    public bool Welded;

    [DataField]
    public float ExternalBound = Atmospherics.OneAtmosphere;

    [DataField]
    public float InternalBound;

    [DataField]
    public int Checks = 1;

    /// <summary>vg13 stalled: its pipe is at 50 atmospheres.</summary>
    public bool Stalled;

    /// <summary>vg13 reducing_pressure: draining the room down to the external bound.</summary>
    public bool Reducing;
}

/// <summary>vg13 unary/outlet_injector: puts out a volume of its pipe's air every 2 s while on.</summary>
[RegisterComponent]
public sealed partial class VgInjectorComponent : Component
{
    [DataField]
    public bool On;

    /// <summary>vg13 volume_rate, litres per 2 s (a tile's worth).</summary>
    [DataField]
    public float VolumeRate = 2500f;

    public const float MaxRate = 10000f;
}

/// <summary>vg13 unary/vent: a passive vent evening out its pipe with the room.</summary>
[RegisterComponent]
public sealed partial class VgPassiveVentComponent : Component
{
    [DataField]
    public bool Welded;
}

/// <summary>vg13 unary/portables_connector: a portable bolted on it joins its network.</summary>
[RegisterComponent]
public sealed partial class VgConnectorComponent : Component
{
    [ViewVariables]
    public EntityUid? Connected;
}

/// <summary>vg13 binary/pump: pumps port 1 into port 2 up to a target pressure.</summary>
[RegisterComponent]
public sealed partial class VgGasPumpComponent : Component
{
    [DataField]
    public bool On;

    [DataField]
    public float Target = Atmospherics.OneAtmosphere;

    public const float MaxPressure = 4500f;
}

/// <summary>vg13 binary/volume_pump: moves a volume of port 1 into port 2 every 2 s.</summary>
[RegisterComponent]
public sealed partial class VgVolumePumpComponent : Component
{
    [DataField]
    public bool On;

    [DataField]
    public float Rate = MaxRate;

    public bool Stalled;

    public const float MaxRate = 200f;
}

/// <summary>vg13 binary/passive_gate: lets port 1 into port 2 while open and higher.</summary>
[RegisterComponent]
public sealed partial class VgPassiveGateComponent : Component
{
    [DataField]
    public bool Open;
}

/// <summary>vg13 binary/valve (and /digital): open, its two sides are one network.</summary>
[RegisterComponent]
public sealed partial class VgValveComponent : Component
{
    [DataField]
    public bool Open;

    /// <summary>vg13 valve/digital: answers signals and needs power.</summary>
    [DataField]
    public bool Digital;

    /// <summary>vg13: a valve turns a second after it's worked.</summary>
    public TimeSpan? TurnAt;
}

/// <summary>vg13 trinary/tvalve: port 1 joins port 3 (straight) or, switched, port 2 (the side).</summary>
[RegisterComponent]
public sealed partial class VgTValveComponent : Component
{
    [DataField]
    public bool Side;

    [DataField]
    public bool Digital;

    public TimeSpan? TurnAt;
}

/// <summary>vg13 trinary/filter: port 1's gas to port 3 up to a target pressure, the filtered gas to port 2.</summary>
[RegisterComponent]
public sealed partial class VgGasFilterComponent : Component
{
    [DataField]
    public bool On;

    [DataField]
    public float Target = Atmospherics.OneAtmosphere;

    /// <summary>vg13 filtered_gas; null filters nothing.</summary>
    [DataField]
    public Gas? Filtered = Gas.Plasma;
}

/// <summary>vg13 trinary/mixer: ports 1 and 2 into port 3 in a set proportion up to a target pressure.</summary>
[RegisterComponent]
public sealed partial class VgGasMixerComponent : Component
{
    [DataField]
    public bool On;

    [DataField]
    public float Target = Atmospherics.OneAtmosphere;

    /// <summary>vg13 node1_concentration (node2's is the rest).</summary>
    [DataField]
    public float Node1 = 0.5f;
}

/// <summary>vg13's radio command to an atmos device with this id tag (receive_signal()).</summary>
[ByRefEvent]
public record struct VgAtmosSignalEvent(Dictionary<string, string> Data);

/// <summary>vg13's gas ids (__DEFINES/gases.dm) for the gases this game has.</summary>
public static class VgGasIds
{
    public static readonly Dictionary<string, Gas> Ids = new()
    {
        ["oxygen"] = Gas.Oxygen,
        ["nitrogen"] = Gas.Nitrogen,
        ["carbon_dioxide"] = Gas.CarbonDioxide,
        ["plasma"] = Gas.Plasma,
        ["sleeping_agent"] = Gas.NitrousOxide,
    };

    public static Gas? Find(string id) => Ids.TryGetValue(id, out var gas) ? gas : null;

    public static string? Id(Gas gas)
    {
        foreach (var (id, g) in Ids)
        {
            if (g == gas)
                return id;
        }
        return null;
    }
}

/// <summary>vg13 pipe/simple/heat_exchanging: shares heat with the room, or radiates it into space.</summary>
[RegisterComponent]
public sealed partial class VgHeatPipeComponent : Component
{
    /// <summary>vg13 radiation_capacity (24000 for manifolds).</summary>
    [DataField]
    public float RadiationCapacity = 30000;

    /// <summary>vg13 icon_temperature: the temperature its glow was last set for.</summary>
    [ViewVariables]
    public float IconTemperature = Atmospherics.T20C;
}

/// <summary>vg13 unary/thermal_plate: shares a quarter of its gas's heat with the room, or radiates in space.</summary>
[RegisterComponent]
public sealed partial class VgThermalPlateComponent : Component
{
    [DataField]
    public float RadiationCapacity = 30000;
}

/// <summary>vg13 unary/heat_exchanger: evens out its gas's temperature with its partner's, the one it faces back to back.</summary>
[RegisterComponent]
public sealed partial class VgHeatExchangerComponent : Component
{
    [ViewVariables]
    public EntityUid? Partner;

    [ViewVariables]
    public TimeSpan LastCycle;
}

/// <summary>vg13 binary/heat_pump, the thermoelectric cooler: pumps heat from its input to its output with power.</summary>
[RegisterComponent]
public sealed partial class VgHeatPumpComponent : Component
{
    [DataField]
    public bool On = true;

    /// <summary>vg13 mtd_limit and mtd_slope_at_zero: the most it can make its output hotter than its input.</summary>
    [DataField]
    public float MtdLimit = 2500;

    [DataField]
    public float MtdSlopeAtZero = 2f / 3f;
}

/// <summary>
///     vg13 trinary/pressure_valve, the conditional valve: when enabled, joins its two ends while a control value
///     (pressure or temperature of one port) is above, or below, a threshold (a constant or another port's value).
/// </summary>
[RegisterComponent]
public sealed partial class VgConditionalValveComponent : Component
{
    [DataField]
    public bool Digital;

    [DataField]
    public bool Enabled;

    [ViewVariables]
    public bool Open;

    /// <summary>vg13 mode: "PRESSURE" or "TEMPERATURE".</summary>
    [DataField]
    public string Mode = "PRESSURE";

    /// <summary>vg13 control_input: "LEFT", "CENTER" or "RIGHT".</summary>
    [DataField]
    public string Control = "CENTER";

    /// <summary>vg13 threshold_source: "LEFT", "CONSTANT" or "RIGHT".</summary>
    [DataField]
    public string Threshold = "CONSTANT";

    [DataField]
    public float Constant;

    /// <summary>vg13 open_on_above_threshold.</summary>
    [DataField]
    public bool Above = true;
}

/// <summary>
///     vg13's freezer and heater (Freezer.dm, unary/cold_sink.dm, unary/heat_source.dm): brings its gas toward its
///     target temperature, cooling only (a freezer) or heating only (a heater).
/// </summary>
[RegisterComponent]
public sealed partial class VgThermalMachineComponent : Component
{
    [DataField]
    public bool Heater;

    [DataField]
    public bool On;

    /// <summary>vg13 current_temperature: the target.</summary>
    [DataField]
    public float Target = Atmospherics.T20C;

    /// <summary>vg13 current_heat_capacity, 1000 with basic parts.</summary>
    [DataField]
    public float HeatCapacity = 1000;

    /// <summary>vg13 FREEZER_MIN/MAX_TEMPERATURE or HEATER_MIN/MAX_TEMPERATURE.</summary>
    [DataField]
    public float MinTemperature = Atmospherics.T0C - 200;

    [DataField]
    public float MaxTemperature = Atmospherics.T20C;
}
