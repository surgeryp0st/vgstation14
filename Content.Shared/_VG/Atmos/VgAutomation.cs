// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/computer/general_air_control/atmos_automation: the atmospherics automations console. While
///     running it runs its automations every 2 s: statements (if, set a device, set a register) built from values
///     (numbers, sums, comparisons, sensor readings, registers). Devices are found by their id_tag on the console's
///     grid.
/// </summary>
[RegisterComponent]
public sealed partial class VgAutomationConsoleComponent : Component
{
    /// <summary>vg13 register_amount.</summary>
    public const int RegisterAmount = 10;

    /// <summary>vg13 on.</summary>
    [ViewVariables]
    public bool On;

    [ViewVariables]
    public List<VgAutomation> Automations = new();

    /// <summary>vg13 registers: numbers the automations can read and write.</summary>
    [ViewVariables]
    public float[] Registers = new float[RegisterAmount];

    /// <summary>
    ///     vg13's subtypes, which come with automations: <c>burnchamber</c> (fuel injector on below 400 K) and
    ///     <c>air_mixing</c> (oxygen and nitrogen injectors and the outlet vent of an air mix tank).
    /// </summary>
    [DataField]
    public string? Preset;

    [ViewVariables]
    public int NextId = 1;

    [ViewVariables]
    public TimeSpan NextProcess;

    /// <summary>vg13 next_run: Run Once at most every 5 s.</summary>
    [ViewVariables]
    public TimeSpan NextRunOnce;
}

/// <summary>
///     One vg13 /datum/automation: its type (vg13's path under /datum/automation/), label, settings and the
///     automations under it. vg13's export JSON reads and writes these directly.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgAutomation
{
    /// <summary>Numbers the console's nodes so the panel can name one.</summary>
    public int Id;

    /// <summary>vg13 type path after /datum/automation/, e.g. <c>if_statement</c> or <c>binary/add</c>.</summary>
    public string Type = "";

    public string? Label;

    /// <summary>The type's settings (vg13 vars) as text; a scrubber's gases are <c>gas:oxygen</c> and so on.</summary>
    public Dictionary<string, string> Vars = new();

    /// <summary>vg13 children: the list of an AND, OR, SUM or AVG, or the fixed operands of a comparison.</summary>
    public List<VgAutomation?> Children = new();

    /// <summary>vg13 if_statement children_then, children_else and condition.</summary>
    public List<VgAutomation> Then = new();
    public List<VgAutomation> Else = new();
    public VgAutomation? Condition;

    public string Var(string name)
    {
        return Vars.TryGetValue(name, out var value) ? value : VgAutomationTypes.Default(Type, name);
    }

    public float Number(string name)
    {
        return float.TryParse(Var(name), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0f;
    }
}

/// <summary>vg13 AUTOM_RT_*: what an automation gives, and so where it can go.</summary>
public enum VgAutomationReturn : byte
{
    /// <summary>Not offered (vg13's binary base type).</summary>
    None,
    /// <summary>AUTOM_RT_NULL: a statement, run in a list.</summary>
    Statement,
    /// <summary>AUTOM_RT_NUM: a value.</summary>
    Number,
}

/// <param name="Path">vg13 type path after /datum/automation/.</param>
/// <param name="Fixed">How many operands it has (a comparison's two), or -1 for a list (AND's).</param>
/// <param name="Device">Which devices its id_tag picks from.</param>
public sealed record VgAutomationType(string Path, string Name, VgAutomationReturn Returns, int Fixed, string? Device,
    params (string Var, string Default)[] Vars);

/// <summary>vg13's automation types, in vg13's order (statements.dm, then implementation/).</summary>
public static class VgAutomationTypes
{
    public const string Sensor = "sensor", Injector = "injector", Pump = "pump", VolumePump = "volume_pump",
        Valve = "valve", Vent = "vent", Scrubber = "scrubber", Emitter = "emitter", Supermatter = "supermatter",
        TValve = "tvalve", ConditionalValve = "cvalve", Gate = "gate", Cooler = "cooler";

    /// <summary>vg13 compare's comparators.</summary>
    public static readonly string[] Comparators =
    {
        "Greater Than", "Greater Than or Equal to", "Less Than", "Less Than or Equal to", "Equal to", "NOT Equal To",
    };

    /// <summary>vg13 XGM noteworthy gases: sensor fields and the gases a scrubber can be set to.</summary>
    public static readonly (string Id, string Short)[] Gases =
    {
        ("oxygen", "O2"), ("nitrogen", "N2"), ("carbon_dioxide", "CO2"), ("plasma", "Plasma"), ("sleeping_agent", "N2O"),
    };

    public static readonly VgAutomationType[] All =
    {
        new("and", "AND statement", VgAutomationReturn.Number, -1, null),
        new("or", "OR statement", VgAutomationReturn.Number, -1, null),
        new("if_statement", "IF statement", VgAutomationReturn.Statement, 0, null),
        new("compare", "comparison", VgAutomationReturn.Number, 2, null, ("cmp", "Greater Than")),
        new("static_value", "Number", VgAutomationReturn.Number, 0, null, ("value", "0")),
        new("sum", "sum statement", VgAutomationReturn.Number, -1, null),
        new("avg", "avg statement", VgAutomationReturn.Number, -1, null),
        new("binary/add", "add", VgAutomationReturn.Number, 2, null),
        new("binary/subtract", "subtract", VgAutomationReturn.Number, 2, null),
        new("binary/multiply", "multiply", VgAutomationReturn.Number, 2, null),
        new("binary/divide", "divide", VgAutomationReturn.Number, 2, null),
        new("binary/modulus", "modulus", VgAutomationReturn.Number, 2, null),
        new("set_conditional_valve_status", "Conditional Valve: Status", VgAutomationReturn.Statement, 0, ConditionalValve,
            ("cvalve", ""), ("enable", "0")),
        new("set_tvalve_state", "Digital T-Valve: Set Open/Closed", VgAutomationReturn.Statement, 0, TValve,
            ("valve", ""), ("state", "0")),
        new("set_valve_state", "Digital Valve: Set Open/Closed", VgAutomationReturn.Statement, 0, Valve,
            ("valve", ""), ("state", "0")),
        new("set_emitter_power", "Emitter: Set Power", VgAutomationReturn.Statement, 0, Emitter,
            ("emitter", ""), ("on", "0")),
        new("set_gas_pump_power", "Gas Pump: Power", VgAutomationReturn.Statement, 0, Pump,
            ("pump", ""), ("state", "0")),
        new("set_gas_pump_pressure", "Gas Pump: Set Pressure", VgAutomationReturn.Statement, 0, Pump,
            ("pump", ""), ("pressure", "0")),
        new("set_cooler_state", "Thermoelectric Cooler: Power", VgAutomationReturn.Statement, 0, Cooler,
            ("cooler", ""), ("state", "0")),
        new("set_injector_power", "Injector: Power", VgAutomationReturn.Statement, 0, Injector,
            ("injector", ""), ("state", "0")),
        new("set_injector_rate", "Injector: Rate", VgAutomationReturn.Statement, 0, Injector,
            ("injector", ""), ("rate", "0")),
        new("set_passive_gate_state", "Passive Gate: Set Open/Closed", VgAutomationReturn.Statement, 0, Gate,
            ("gate", ""), ("state", "0")),
        new("get_register_data", "Register: Get Data", VgAutomationReturn.Number, 1, null),
        new("set_register_data", "Register: Set Data", VgAutomationReturn.Statement, 2, null),
        new("set_scrubber_mode", "Scrubber: Mode", VgAutomationReturn.Statement, 0, Scrubber,
            ("scrubber", ""), ("mode", "1")),
        new("set_scrubber_power", "Scrubber: Power", VgAutomationReturn.Statement, 0, Scrubber,
            ("scrubber", ""), ("state", "0")),
        new("set_scrubber_gasses", "Scrubber: Gasses", VgAutomationReturn.Statement, 0, Scrubber,
            ("scrubber", "")),
        new("get_sensor_data", "Sensor: Get Data", VgAutomationReturn.Number, 0, Sensor,
            ("field", "temperature"), ("sensor", "")),
        new("get_sm_sensor_data", "Supermatter: Get Monitor Data", VgAutomationReturn.Number, 0, Supermatter,
            ("field", "instability"), ("sensor", "")),
        new("set_vent_pump_mode", "Vent Pump: Mode", VgAutomationReturn.Statement, 0, Vent,
            ("vent_pump", ""), ("mode", "blow"), ("vent_type", "0")),
        new("set_vent_pump_power", "Vent Pump: Power", VgAutomationReturn.Statement, 0, Vent,
            ("vent_pump", ""), ("state", "0"), ("mode", "0")),
        new("set_vent_pump_pressure", "Vent Pump: Pressure Settings", VgAutomationReturn.Statement, 0, Vent,
            ("vent_pump", ""), ("intpressureout", "0"), ("intpressurein", "0"), ("extpressure", "0"), ("mode", "0")),
        new("set_vent_pressure_checks", "Vent Pump: Pressure Checks", VgAutomationReturn.Statement, 0, Vent,
            ("vent_pump", ""), ("checks", "1"), ("mode", "0")),
        new("set_volume_pump_power", "Volume Pump: Power", VgAutomationReturn.Statement, 0, VolumePump,
            ("pump", ""), ("state", "0")),
        new("set_volume_pump_rate", "Volume Pump: Rate", VgAutomationReturn.Statement, 0, VolumePump,
            ("pump", ""), ("rate", "0")),
    };

    private static readonly Dictionary<string, VgAutomationType> ByPath = new();

    static VgAutomationTypes()
    {
        foreach (var type in All)
            ByPath[type.Path] = type;
    }

    public static VgAutomationType? Get(string path)
    {
        return ByPath.GetValueOrDefault(path);
    }

    public static string Default(string path, string var)
    {
        if (Get(path) is { } type)
        {
            foreach (var (name, value) in type.Vars)
            {
                if (name == var)
                    return value;
            }
        }
        return var.StartsWith("gas:") ? "0" : "";
    }

    /// <summary>Whether a setting is one of the type's (a scrubber's gases included).</summary>
    public static bool HasVar(string path, string var)
    {
        if (path == "set_scrubber_gasses" && var.StartsWith("gas:"))
            return true;
        if (Get(path) is not { } type)
            return false;
        foreach (var (name, _) in type.Vars)
        {
            if (name == var)
                return true;
        }
        return false;
    }

    /// <summary>A new automation of this type, as vg13's New(): its operands empty, its settings default.</summary>
    public static VgAutomation Make(string path)
    {
        var node = new VgAutomation { Type = path };
        if (Get(path) is { Fixed: > 0 } type)
        {
            for (var i = 0; i < type.Fixed; i++)
                node.Children.Add(null);
        }
        return node;
    }
}

[Serializable, NetSerializable]
public enum VgAutomationVisuals : byte
{
    Running,
}

[Serializable, NetSerializable]
public enum VgAutomationUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgAutomationState(bool on, List<VgAutomation> automations, float[] registers,
    Dictionary<string, List<string>> devices) : BoundUserInterfaceState
{
    public readonly bool On = on;
    public readonly List<VgAutomation> Automations = automations;
    public readonly float[] Registers = registers;
    /// <summary>The id_tags of each kind of device on the console's grid, for vg13's pickers.</summary>
    public readonly Dictionary<string, List<string>> Devices = devices;
}

/// <summary>
///     A click in vg13's console page. <see cref="Node"/> is the automation it's about (0 for the console);
///     <see cref="Slot"/> is a list (<c>children</c>, <c>then</c>, <c>else</c>), <c>condition</c>, or a setting's
///     name; <see cref="Text"/> is a type, a setting's new value, a label or imported code.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgAutomationMessage(string action, int node = 0, string slot = "", int index = 0, string text = "")
    : BoundUserInterfaceMessage
{
    public readonly string Action = action;
    public readonly int Node = node;
    public readonly string Slot = slot;
    public readonly int Index = index;
    public readonly string Text = text;
}

/// <summary>vg13 "Export": the console's automations as vg13's JSON, to show to whoever asked.</summary>
[Serializable, NetSerializable]
public sealed class VgAutomationExportMessage(string code) : BoundUserInterfaceMessage
{
    public readonly string Code = code;
}
