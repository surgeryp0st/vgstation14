using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/computer/general_air_control and large_tank_control (atmo_control.dm): a console showing
///     the readings of its air sensors and meters (found by vg13 id_tag, under the names the map gives them); a tank
///     control also runs its tank's input injector and output vent.
/// </summary>
[RegisterComponent]
public sealed partial class VgAirControlComponent : Component
{
    [DataField]
    public List<VgAirControlSensor> Sensors = new();

    /// <summary>vg13 large_tank_control: shows the Tank Control System.</summary>
    [DataField]
    public bool TankControl;

    /// <summary>vg13 input_tag: an outlet injector (or vent) filling the tank.</summary>
    [DataField]
    public string InputTag = "";

    /// <summary>vg13 output_tag: a vent siphoning the tank into the pipes.</summary>
    [DataField]
    public string OutputTag = "";

    /// <summary>vg13 pressure_setting: the output vent's pipe pressure limit, sent when set.</summary>
    [DataField]
    public float PressureSetting = 101.325f * 45f;
}

[DataDefinition]
public sealed partial class VgAirControlSensor
{
    [DataField(required: true)]
    public string Tag = "";

    [DataField(required: true)]
    public string Name = "";
}

[Serializable, NetSerializable]
public enum VgAirControlUiKey : byte
{
    Key,
}

/// <summary>A sensor's report: null if it can't be found; each metric null if it doesn't monitor it.</summary>
[Serializable, NetSerializable]
public sealed class VgAirSensorReading(string name, bool found, float? pressure, float? temperature, List<VgGasPercent> gases)
{
    public readonly string Name = name;
    public readonly bool Found = found;
    public readonly float? Pressure = pressure;
    public readonly float? Temperature = temperature;
    public readonly List<VgGasPercent> Gases = gases;
}

[Serializable, NetSerializable]
public sealed class VgGasPercent(string gas, float percent)
{
    /// <summary>vg13's short name: O2, N2, CO2, Plasma, N2O.</summary>
    public readonly string Gas = gas;
    public readonly float Percent = percent;
}

/// <summary>A tank's input or output device: whether there's a tag, whether it's found, its power and its setting.</summary>
[Serializable, NetSerializable]
public sealed class VgAirControlDevice(bool tagged, bool found, bool power, float setting)
{
    public readonly bool Tagged = tagged;
    public readonly bool Found = found;
    public readonly bool Power = power;
    public readonly float Setting = setting;
}

[Serializable, NetSerializable]
public sealed class VgAirControlState(List<VgAirSensorReading> sensors, bool tankControl, VgAirControlDevice input, VgAirControlDevice output)
    : BoundUserInterfaceState
{
    public readonly List<VgAirSensorReading> Sensors = sensors;
    public readonly bool TankControl = tankControl;
    public readonly VgAirControlDevice Input = input;
    public readonly VgAirControlDevice Output = output;
}

/// <summary>vg13 Topic(): in_toggle_injector, in_set_rate, out_toggle_power or out_set_pressure (with its value).</summary>
[Serializable, NetSerializable]
public sealed class VgAirControlMessage(string command, float value = 0f) : BoundUserInterfaceMessage
{
    public readonly string Command = command;
    public readonly float Value = value;
}
