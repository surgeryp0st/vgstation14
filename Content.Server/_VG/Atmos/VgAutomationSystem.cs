// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Server._VG.Engine;
using Content.Server.Atmos.Piping.Binary.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos.Piping.Binary.Systems;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13's atmospherics automations console (atmos_automation/console.dm, statements.dm, implementation/). Running,
///     it runs each of its automations every 2 s; Run Once runs them once and stops it. Automations are vg13's types
///     (<see cref="VgAutomationTypes"/>), built from the panel or imported from vg13's JSON. A device or sensor is
///     the one with that id_tag on the console's grid; vg13 also kept to the console's radio frequency.
/// </summary>
public sealed class VgAutomationSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private GasOutletInjectorSystem _injectors = default!;
    [Dependency] private GasValveSystem _valves = default!;
    [Dependency] private GasVentPumpSystem _vents = default!;
    [Dependency] private GasVentScrubberSystem _scrubbers = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedGasPressurePumpSystem _pumps = default!;
    [Dependency] private SharedGasVolumePumpSystem _volumePumps = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgAirControlSystem _airControl = default!;
    [Dependency] private Content.Server._VG.Engine.VgSupermatterSystem _supermatter = default!;
    [Dependency] private VgEmitterSystem _emitters = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    private const string TypePrefix = "/datum/automation/";
    /// <summary>vg13 automation label.</summary>
    public const string DefaultLabel = "Unnamed Script";

    private static readonly Dictionary<string, Gas> GasIds = Content.Shared._VG.Atmos.Pipes.VgGasIds.Ids;
    private static readonly Dictionary<string, Gas> UnusedGasIds = new()
    {
        ["oxygen"] = Gas.Oxygen,
        ["nitrogen"] = Gas.Nitrogen,
        ["carbon_dioxide"] = Gas.CarbonDioxide,
        ["plasma"] = Gas.Plasma,
        ["sleeping_agent"] = Gas.NitrousOxide,
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAutomationConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAutomationConsoleComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgAutomationConsoleComponent, VgAutomationMessage>(OnMessage);
    }

    private void OnMapInit(Entity<VgAutomationConsoleComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        switch (ent.Comp.Preset)
        {
            case null:
                break;
            case "burnchamber":
                BuildBurnChamber(ent.Comp);
                break;
            case "air_mixing":
                BuildAirMixing(ent.Comp);
                break;
            default:
                Log.Error($"{ToPrettyString(ent)}: unknown automation preset {ent.Comp.Preset}.");
                break;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAutomationConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            // vg13 process(): a console without power does nothing.
            if (comp.On && _power.IsPowered(uid))
                Run((uid, comp));
            if (_ui.IsUiOpen(uid, VgAutomationUiKey.Key))
                UpdateUi((uid, comp));
        }
    }

    /// <summary>Runs each automation once.</summary>
    public void Run(Entity<VgAutomationConsoleComponent> ent)
    {
        foreach (var automation in ent.Comp.Automations.ToList())
            Process(ent, automation);
    }

    #region Running

    /// <summary>vg13 automation process(): what a statement does.</summary>
    private void Process(Entity<VgAutomationConsoleComponent> ent, VgAutomation a)
    {
        switch (a.Type)
        {
            case "if_statement":
                if (a.Condition == null)
                    return;
                foreach (var stmt in (Evaluate(ent, a.Condition) != 0 ? a.Then : a.Else).ToList())
                    Process(ent, stmt);
                return;
            case "set_register_data":
                if (a.Children.Count < 2 || a.Children[0] is not { } registerId || a.Children[1] is not { } value)
                    return;
                ent.Comp.Registers[Register(Evaluate(ent, registerId))] = Evaluate(ent, value);
                return;
            case "set_injector_power":
                if (Tagged<GasOutletInjectorComponent>(ent, a.Var("injector")) is { } injector)
                    _injectors.VgSetPower(injector, Comp<GasOutletInjectorComponent>(injector), a.Number("state") != 0);
                return;
            case "set_injector_rate":
                if (Tagged<GasOutletInjectorComponent>(ent, a.Var("injector")) is { } rated)
                    _injectors.VgSetRate(Comp<GasOutletInjectorComponent>(rated), a.Number("rate"));
                return;
            case "set_gas_pump_power":
                if (Tagged<GasPressurePumpComponent>(ent, a.Var("pump")) is { } pump)
                    _pumps.VgCommand((pump, Comp<GasPressurePumpComponent>(pump)), a.Number("state") != 0);
                return;
            case "set_gas_pump_pressure":
                if (Tagged<GasPressurePumpComponent>(ent, a.Var("pump")) is { } pressured)
                    _pumps.VgCommand((pressured, Comp<GasPressurePumpComponent>(pressured)), null, a.Number("pressure"));
                return;
            case "set_volume_pump_power":
                if (Tagged<GasVolumePumpComponent>(ent, a.Var("pump")) is { } volume)
                    _volumePumps.VgCommand((volume, Comp<GasVolumePumpComponent>(volume)), a.Number("state") != 0);
                return;
            case "set_volume_pump_rate":
                if (Tagged<GasVolumePumpComponent>(ent, a.Var("pump")) is { } volumeRated)
                    _volumePumps.VgCommand((volumeRated, Comp<GasVolumePumpComponent>(volumeRated)), null, a.Number("rate"));
                return;
            case "set_valve_state":
                if (Tagged<GasValveComponent>(ent, a.Var("valve")) is { } valve)
                    _valves.Set(valve, Comp<GasValveComponent>(valve), a.Number("state") != 0);
                return;
            case "set_vent_pump_mode":
                if (Tagged<GasVentPumpComponent>(ent, a.Var("vent_pump")) is { } moded)
                    _vents.VgCommand(moded, Comp<GasVentPumpComponent>(moded), null, release: a.Var("mode") == "blow");
                return;
            case "set_vent_pump_power":
                if (Tagged<GasVentPumpComponent>(ent, a.Var("vent_pump")) is { } vent)
                    _vents.VgCommand(vent, Comp<GasVentPumpComponent>(vent), a.Number("state") != 0);
                return;
            case "set_vent_pump_pressure":
                // vg13: a setting of 0 is left alone; a dual-port vent's input bound has no counterpart here.
                if (Tagged<GasVentPumpComponent>(ent, a.Var("vent_pump")) is { } bounded)
                {
                    var internalPressure = a.Number("intpressureout");
                    var externalPressure = a.Number("extpressure");
                    _vents.VgCommand(bounded, Comp<GasVentPumpComponent>(bounded), null,
                        externalPressure: externalPressure != 0 ? externalPressure : null,
                        internalPressure: internalPressure != 0 ? internalPressure : null);
                }
                return;
            case "set_vent_pressure_checks":
                // vg13 checks: 1 external, 2 internal (a dual-port vent's inward one), 4 a dual-port vent's outward.
                if (Tagged<GasVentPumpComponent>(ent, a.Var("vent_pump")) is { } checkedVent)
                {
                    var checks = (int) a.Number("checks");
                    var bound = VentPressureBound.NoBound;
                    if ((checks & 1) != 0)
                        bound |= VentPressureBound.ExternalBound;
                    if ((checks & 6) != 0)
                        bound |= VentPressureBound.InternalBound;
                    _vents.VgCommand(checkedVent, Comp<GasVentPumpComponent>(checkedVent), null, checks: bound);
                }
                return;
            case "set_scrubber_mode":
                if (Tagged<GasVentScrubberComponent>(ent, a.Var("scrubber")) is { } scrubbing)
                    _scrubbers.VgCommand(scrubbing, Comp<GasVentScrubberComponent>(scrubbing), null, a.Number("mode") != 0);
                return;
            case "set_scrubber_power":
                if (Tagged<GasVentScrubberComponent>(ent, a.Var("scrubber")) is { } scrubber)
                    _scrubbers.VgCommand(scrubber, Comp<GasVentScrubberComponent>(scrubber), a.Number("state") != 0);
                return;
            case "set_scrubber_gasses":
                if (Tagged<GasVentScrubberComponent>(ent, a.Var("scrubber")) is { } filtering)
                {
                    var gases = new Dictionary<Gas, bool>();
                    foreach (var (id, gas) in GasIds)
                        gases[gas] = a.Number("gas:" + id) != 0;
                    _scrubbers.VgCommand(filtering, Comp<GasVentScrubberComponent>(filtering), null, gases: gases);
                }
                return;
            case "set_emitter_power":
                // vg13 emitter receive_signal(): only a bolted, welded emitter answers.
                if (Tagged<VgEmitterComponent>(ent, a.Var("emitter")) is { } emitter &&
                    TryComp<VgWrenchableComponent>(emitter, out var wrench) && wrench.State == 2 &&
                    Transform(emitter).Anchored)
                {
                    var emitterComp = Comp<VgEmitterComponent>(emitter);
                    var on = a.Number("on") != 0;
                    if (on && !emitterComp.Active)
                        _emitters.TurnOn((emitter, emitterComp));
                    else if (!on && emitterComp.Active)
                        _emitters.TurnOff((emitter, emitterComp));
                }
                return;
        }
    }

    /// <summary>vg13 automation Evaluate(): what a value gives (0 for anything else).</summary>
    private float Evaluate(Entity<VgAutomationConsoleComponent> ent, VgAutomation? a)
    {
        if (a == null)
            return 0;
        var children = a.Children.OfType<VgAutomation>().ToList();
        switch (a.Type)
        {
            case "and":
                return children.Count > 0 && children.All(c => Evaluate(ent, c) != 0) ? 1 : 0;
            case "or":
                return children.Any(c => Evaluate(ent, c) != 0) ? 1 : 0;
            case "sum":
                return children.Sum(c => Evaluate(ent, c));
            case "avg":
                return children.Count == 0 ? 0 : children.Sum(c => Evaluate(ent, c)) / children.Count;
            case "static_value":
                return a.Number("value");
            case "compare":
            {
                if (a.Children.Count < 2 || a.Children[0] is not { } l || a.Children[1] is not { } r)
                    return 0;
                var left = Evaluate(ent, l);
                var right = Evaluate(ent, r);
                return a.Var("cmp") switch
                {
                    "Greater Than" => left > right,
                    "Greater Than or Equal to" => left >= right,
                    "Less Than" => left < right,
                    "Less Than or Equal to" => left <= right,
                    "Equal to" => left == right,
                    "NOT Equal To" => left != right,
                    _ => false,
                } ? 1 : 0;
            }
            case "binary/add" or "binary/subtract" or "binary/multiply" or "binary/divide" or "binary/modulus":
            {
                if (a.Children.Count < 2 || a.Children[0] is not { } l || a.Children[1] is not { } r)
                    return 0;
                var x = Evaluate(ent, l);
                var y = Evaluate(ent, r);
                return a.Type switch
                {
                    "binary/add" => x + y,
                    "binary/subtract" => x - y,
                    "binary/multiply" => x * y,
                    // vg13: dividing by zero gives infinity; % works on whole numbers.
                    "binary/divide" => y == 0 ? float.PositiveInfinity : x / y,
                    _ => (int) y == 0 ? float.PositiveInfinity : (int) x % (int) y,
                };
            }
            case "get_register_data":
                return a.Children.Count > 0 && a.Children[0] is { } field
                    ? ent.Comp.Registers[Register(Evaluate(ent, field))]
                    : 0;
            case "get_sensor_data":
                return _airControl.SensorValue(Transform(ent).GridUid, a.Var("sensor"), a.Var("field")) ?? 0;
            case "get_sm_sensor_data":
                return _supermatter.SensorValue(ent, a.Var("sensor"), a.Var("field")) ?? 0;
        }
        return 0;
    }

    /// <summary>A register's index from vg13's 1-based register number, clamped.</summary>
    private static int Register(float number)
    {
        if (float.IsNaN(number))
            number = 1;
        return Math.Clamp((int) MathF.Min(MathF.Max(number, 1), VgAutomationConsoleComponent.RegisterAmount), 1,
            VgAutomationConsoleComponent.RegisterAmount) - 1;
    }

    /// <summary>The device with this id_tag on the console's grid.</summary>
    private EntityUid? Tagged<T>(EntityUid console, string tag) where T : IComponent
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

    private List<string> Tags<T>(EntityUid console) where T : IComponent
    {
        var grid = Transform(console).GridUid;
        var tags = new SortedSet<string>();
        var query = EntityQueryEnumerator<VgIdTagComponent, T, TransformComponent>();
        while (query.MoveNext(out _, out var idTag, out _, out var xform))
        {
            if (idTag.IdTag.Length > 0 && xform.GridUid == grid)
                tags.Add(idTag.IdTag);
        }
        return tags.ToList();
    }

    #endregion

    #region Panel

    private void UpdateUi(Entity<VgAutomationConsoleComponent> ent)
    {
        var devices = new Dictionary<string, List<string>>
        {
            [VgAutomationTypes.Sensor] = Tags<VgGasSensorComponent>(ent),
            [VgAutomationTypes.Injector] = Tags<GasOutletInjectorComponent>(ent),
            [VgAutomationTypes.Pump] = Tags<GasPressurePumpComponent>(ent),
            [VgAutomationTypes.VolumePump] = Tags<GasVolumePumpComponent>(ent),
            [VgAutomationTypes.Valve] = Tags<GasValveComponent>(ent),
            [VgAutomationTypes.Vent] = Tags<GasVentPumpComponent>(ent),
            [VgAutomationTypes.Scrubber] = Tags<GasVentScrubberComponent>(ent),
            [VgAutomationTypes.Emitter] = Tags<VgEmitterComponent>(ent),
            [VgAutomationTypes.Supermatter] = _supermatter.Tags(ent),
        };
        _ui.SetUiState(ent.Owner, VgAutomationUiKey.Key, new VgAutomationState(ent.Comp.On,
            ent.Comp.Automations, (float[]) ent.Comp.Registers.Clone(), devices));
    }

    private void SetOn(Entity<VgAutomationConsoleComponent> ent, bool on)
    {
        ent.Comp.On = on;
        _appearance.SetData(ent, VgAutomationVisuals.Running, on);
    }

    /// <summary>vg13 Topic(): the console's links.</summary>
    private void OnMessage(Entity<VgAutomationConsoleComponent> ent, ref VgAutomationMessage args)
    {
        if (!_power.IsPowered(ent.Owner))
            return;
        var comp = ent.Comp;
        var user = args.Actor;
        switch (args.Action)
        {
            case "on":
                SetOn(ent, !comp.On);
                break;
            case "runonce":
                if (_timing.CurTime < comp.NextRunOnce)
                {
                    _popup.PopupEntity(Loc.GetString("vg-automation-run-once-too-quickly"), ent, user);
                    return;
                }
                SetOn(ent, false);
                comp.NextRunOnce = _timing.CurTime + TimeSpan.FromSeconds(5);
                Run(ent);
                _popup.PopupEntity(Loc.GetString("vg-automation-run-once-done"), ent, user);
                break;
            case "add":
                Add(ent, args.Node, args.Slot, args.Text);
                break;
            case "set_child":
                SetChild(ent, args.Node, args.Slot, args.Index, args.Text);
                break;
            case "remove":
                if (args.Node == 0)
                    comp.Automations.Clear();
                else
                    Remove(comp, args.Node);
                break;
            case "label":
                if (Find(comp, args.Node) is { } labelled && args.Text.Trim().Length > 0)
                    labelled.Label = args.Text.Trim()[..Math.Min(args.Text.Trim().Length, 50)];
                break;
            case "set":
                Set(comp, args.Node, args.Slot, args.Text);
                break;
            case "register":
                if (args.Index is >= 1 and <= VgAutomationConsoleComponent.RegisterAmount &&
                    float.TryParse(args.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var registerValue))
                {
                    comp.Registers[args.Index - 1] = registerValue;
                }
                break;
            case "export":
                _ui.ServerSendUiMessage(ent.Owner, VgAutomationUiKey.Key, new VgAutomationExportMessage(Export(comp)), user);
                return;
            case "import":
                if (!Import(comp, args.Text))
                    _popup.PopupEntity(Loc.GetString("vg-automation-invalid-json"), ent, user);
                break;
            // vg13's Reset links do nothing: no automation type has anything to reset.
            case "reset":
                return;
            default:
                return;
        }
        UpdateUi(ent);
    }

    /// <summary>Gives a new automation and everything under it ids.</summary>
    private static VgAutomation Number(VgAutomationConsoleComponent comp, VgAutomation a)
    {
        a.Id = comp.NextId++;
        foreach (var child in a.Children)
        {
            if (child != null)
                Number(comp, child);
        }
        foreach (var child in a.Then.Concat(a.Else))
            Number(comp, child);
        if (a.Condition != null)
            Number(comp, a.Condition);
        return a;
    }

    private static VgAutomation? Make(VgAutomationConsoleComponent comp, string type, VgAutomationReturn wanted)
    {
        if (VgAutomationTypes.Get(type) is not { } t || t.Returns != wanted)
            return null;
        return Number(comp, VgAutomationTypes.Make(type));
    }

    /// <summary>vg13 "add": a statement at the top, a value in an AND/OR/SUM/AVG list, a statement under THEN or ELSE.</summary>
    private void Add(Entity<VgAutomationConsoleComponent> ent, int node, string slot, string type)
    {
        var comp = ent.Comp;
        if (node == 0)
        {
            if (Make(comp, type, VgAutomationReturn.Statement) is { } top)
                comp.Automations.Add(top);
            return;
        }
        if (Find(comp, node) is not { } parent)
            return;
        switch (slot)
        {
            case "children" when VgAutomationTypes.Get(parent.Type) is { Fixed: -1 }:
                if (Make(comp, type, VgAutomationReturn.Number) is { } value)
                    parent.Children.Add(value);
                break;
            case "then" when parent.Type == "if_statement":
                if (Make(comp, type, VgAutomationReturn.Statement) is { } then)
                    parent.Then.Add(then);
                break;
            case "else" when parent.Type == "if_statement":
                if (Make(comp, type, VgAutomationReturn.Statement) is { } otherwise)
                    parent.Else.Add(otherwise);
                break;
        }
    }

    /// <summary>vg13 set_field / setfield / set_condition: a comparison's or operation's operand, or an IF's condition.</summary>
    private void SetChild(Entity<VgAutomationConsoleComponent> ent, int node, string slot, int index, string type)
    {
        var comp = ent.Comp;
        if (Find(comp, node) is not { } parent || Make(comp, type, VgAutomationReturn.Number) is not { } value)
            return;
        if (slot == "condition" && parent.Type == "if_statement")
            parent.Condition = value;
        else if (slot == "children" && VgAutomationTypes.Get(parent.Type) is { Fixed: > 0 } t && index >= 0 && index < t.Fixed)
        {
            while (parent.Children.Count < t.Fixed)
                parent.Children.Add(null);
            parent.Children[index] = value;
        }
    }

    /// <summary>A setting changed from the panel, checked against what vg13's pickers offer.</summary>
    private void Set(VgAutomationConsoleComponent comp, int node, string var, string value)
    {
        if (Find(comp, node) is not { } a || !VgAutomationTypes.HasVar(a.Type, var) || value.Length > 50)
            return;
        var old = VgAutomationTypes.Default(a.Type, var);
        var numeric = float.TryParse(old, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        if (numeric && !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return;
        switch (var)
        {
            case "cmp" when !VgAutomationTypes.Comparators.Contains(value):
            case "field" when a.Type == "get_sm_sensor_data" && value is not ("damage" or "instability" or "power"):
            case "field" when a.Type == "get_sensor_data" && value != "temperature" && value != "pressure" && VgAutomationTypes.Gases.All(g => g.Id != value):
            case "mode" when a.Type == "set_vent_pump_mode" && value != "blow" && value != "siphon":
                return;
        }
        a.Vars[var] = value;
    }

    private static VgAutomation? Find(VgAutomationConsoleComponent comp, int id)
    {
        foreach (var a in comp.Automations)
        {
            if (Find(a, id) is { } found)
                return found;
        }
        return null;
    }

    private static VgAutomation? Find(VgAutomation a, int id)
    {
        if (a.Id == id)
            return a;
        foreach (var child in a.Children.OfType<VgAutomation>().Concat(a.Then).Concat(a.Else))
        {
            if (Find(child, id) is { } found)
                return found;
        }
        return a.Condition != null ? Find(a.Condition, id) : null;
    }

    /// <summary>vg13 "remove": an automation out of the list it's in.</summary>
    private static void Remove(VgAutomationConsoleComponent comp, int id)
    {
        if (comp.Automations.RemoveAll(a => a.Id == id) > 0)
            return;
        foreach (var a in comp.Automations)
        {
            if (Remove(a, id))
                return;
        }
    }

    private static bool Remove(VgAutomation a, int id)
    {
        if (a.Then.RemoveAll(c => c.Id == id) > 0 || a.Else.RemoveAll(c => c.Id == id) > 0)
            return true;
        if (VgAutomationTypes.Get(a.Type) is { Fixed: -1 } && a.Children.RemoveAll(c => c?.Id == id) > 0)
            return true;
        foreach (var child in a.Children.OfType<VgAutomation>().Concat(a.Then).Concat(a.Else))
        {
            if (Remove(child, id))
                return true;
        }
        return a.Condition != null && Remove(a.Condition, id);
    }

    #endregion

    #region vg13 JSON

    /// <summary>vg13 DumpCode().</summary>
    public string Export(VgAutomationConsoleComponent comp)
    {
        var array = new JsonArray();
        foreach (var a in comp.Automations)
            array.Add(Export(a));
        return array.ToJsonString();
    }

    private static JsonNode? Export(VgAutomation? a)
    {
        if (a == null)
            return null;
        var json = new JsonObject { ["type"] = TypePrefix + a.Type };
        if (a.Label != null && a.Label != DefaultLabel)
            json["label"] = a.Label;
        if (a.Children.Count > 0)
            json["children"] = new JsonArray(a.Children.Select(Export).ToArray());
        if (a.Then.Count > 0)
            json["then"] = new JsonArray(a.Then.Select(Export).ToArray());
        if (a.Else.Count > 0)
            json["else"] = new JsonArray(a.Else.Select(Export).ToArray());
        if (a.Condition != null)
            json["condition"] = Export(a.Condition);

        if (VgAutomationTypes.Get(a.Type) is { } type)
        {
            foreach (var (name, _) in type.Vars)
                json[name] = Value(a.Var(name), VgAutomationTypes.Default(a.Type, name));
        }
        if (a.Type == "set_scrubber_gasses")
        {
            var gases = new JsonObject();
            foreach (var (id, _) in VgAutomationTypes.Gases)
                gases[id] = (int) a.Number("gas:" + id);
            json["gasses"] = gases;
        }
        return json;
    }

    /// <summary>A setting as vg13 writes it: a number, text, or null for an unset device.</summary>
    private static JsonNode? Value(string value, string defaultValue)
    {
        if (float.TryParse(defaultValue, NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return JsonValue.Create(number);
        }
        return value.Length == 0 ? null : JsonValue.Create(value);
    }

    /// <summary>vg13 ReadCode(): appends the automations in vg13's JSON; false if it isn't JSON.</summary>
    public bool Import(VgAutomationConsoleComponent comp, string code)
    {
        if (code.Length > 65536)
            return false;
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(code);
        }
        catch (JsonException)
        {
            return false;
        }
        if (root is not JsonArray array)
            return root != null;
        foreach (var item in array)
        {
            if (Import(item, 0) is { } a && VgAutomationTypes.Get(a.Type)?.Returns == VgAutomationReturn.Statement)
                comp.Automations.Add(Number(comp, a));
        }
        return true;
    }

    private static VgAutomation? Import(JsonNode? node, int depth)
    {
        // Deeper than any script anyone writes by hand.
        if (node is not JsonObject json || depth > 32 || Text(json["type"]) is not { } typePath ||
            !typePath.StartsWith(TypePrefix) || VgAutomationTypes.Get(typePath[TypePrefix.Length..]) is not { } type)
        {
            return null;
        }

        var a = VgAutomationTypes.Make(type.Path);
        if (Text(json["label"]) is { } label)
            a.Label = label[..Math.Min(label.Length, 50)];
        foreach (var (name, _) in type.Vars)
        {
            if (json.ContainsKey(name))
                a.Vars[name] = Text(json[name]) ?? "";
        }
        if (type.Path == "set_scrubber_gasses" && json["gasses"] is JsonObject gases)
        {
            foreach (var (id, value) in gases)
            {
                if (VgAutomationTypes.Gases.Any(g => g.Id == id))
                    a.Vars["gas:" + id] = Text(value) ?? "0";
            }
        }

        if (json["children"] is JsonArray children)
        {
            // vg13 unpackChildren(): a null stays (a comparison's empty side), an unknown type is dropped.
            var list = new List<VgAutomation?>();
            foreach (var child in children)
            {
                if (child == null)
                    list.Add(null);
                else if (Import(child, depth + 1) is { } c)
                    list.Add(c);
            }
            if (type.Fixed > 0)
            {
                for (var i = 0; i < type.Fixed; i++)
                    a.Children[i] = i < list.Count ? list[i] : null;
            }
            else if (type.Fixed == -1)
            {
                a.Children = list.Where(c => c != null).ToList();
            }
        }
        if (type.Path == "if_statement")
        {
            if (json["then"] is JsonArray then)
                a.Then = then.Select(c => Import(c, depth + 1)).OfType<VgAutomation>().ToList();
            if (json["else"] is JsonArray otherwise)
                a.Else = otherwise.Select(c => Import(c, depth + 1)).OfType<VgAutomation>().ToList();
            a.Condition = Import(json["condition"], depth + 1);
        }
        return a;
    }

    private static string? Text(JsonNode? node)
    {
        if (node is not JsonValue value)
            return null;
        if (value.TryGetValue<string>(out var s))
            return s;
        if (value.TryGetValue<double>(out var d))
            return d.ToString(CultureInfo.InvariantCulture);
        if (value.TryGetValue<bool>(out var b))
            return b ? "1" : "0";
        return null;
    }

    #endregion

    #region vg13's subtypes

    private static VgAutomation Compare(VgAutomation left, VgAutomation right, string comparator)
    {
        var compare = VgAutomationTypes.Make("compare");
        compare.Vars["cmp"] = comparator;
        compare.Children[0] = left;
        compare.Children[1] = right;
        return compare;
    }

    private static VgAutomation NumberValue(float value)
    {
        var number = VgAutomationTypes.Make("static_value");
        number.Vars["value"] = value.ToString(CultureInfo.InvariantCulture);
        return number;
    }

    private static VgAutomation Sensor(string tag, string field)
    {
        var sensor = VgAutomationTypes.Make("get_sensor_data");
        sensor.Vars["sensor"] = tag;
        sensor.Vars["field"] = field;
        return sensor;
    }

    private static VgAutomation Device(string type, string var, string tag, int state)
    {
        var device = VgAutomationTypes.Make(type);
        device.Vars[var] = tag;
        device.Vars["state"] = state.ToString(CultureInfo.InvariantCulture);
        return device;
    }

    private static VgAutomation If(string? label, VgAutomation condition, VgAutomation? then, VgAutomation? otherwise)
    {
        var i = VgAutomationTypes.Make("if_statement");
        i.Label = label;
        i.Condition = condition;
        if (then != null)
            i.Then.Add(then);
        if (otherwise != null)
            i.Else.Add(otherwise);
        return i;
    }

    /// <summary>vg13 atmos_automation/burnchamber New(): the fuel injector on below 400 K, off above.</summary>
    private static void BuildBurnChamber(VgAutomationConsoleComponent comp)
    {
        comp.Automations.Add(Number(comp, If("Fuel Injector On",
            Compare(Sensor("inc_sensor", "temperature"), NumberValue(400), "Less Than"),
            Device("set_injector_power", "injector", "inc_in", 1),
            Device("set_injector_power", "injector", "inc_in", 0))));
    }

    /// <summary>vg13 atmos_automation/air_mixing New(): oxygen to 20%, nitrogen between 100 and 5000 kPa, the outlet.</summary>
    private static void BuildAirMixing(VgAutomationConsoleComponent comp)
    {
        const string sensor = "air_sensor", o2 = "air_o2_in", n2 = "air_n2_in", outlet = "air_out";
        comp.Automations.Add(Number(comp, If("Oxygen Injection",
            Compare(Sensor(sensor, "oxygen"), NumberValue(20), "Less Than or Equal to"),
            Device("set_injector_power", "injector", o2, 1),
            Device("set_injector_power", "injector", o2, 0))));

        comp.Automations.Add(Number(comp, If("Nitrogen Injection",
            Compare(Sensor(sensor, "pressure"), NumberValue(100), "Less Than"),
            Device("set_injector_power", "injector", n2, 1),
            If(null, Compare(Sensor(sensor, "pressure"), NumberValue(5000), "Greater Than"),
                Device("set_injector_power", "injector", n2, 0), null))));

        var both = VgAutomationTypes.Make("and");
        both.Children.Add(Compare(Sensor(sensor, "pressure"), NumberValue(5000), "Greater Than or Equal to"));
        both.Children.Add(Compare(Sensor(sensor, "oxygen"), NumberValue(20), "Greater Than or Equal to"));
        var either = VgAutomationTypes.Make("or");
        either.Children.Add(Compare(Sensor(sensor, "pressure"), NumberValue(100), "Less Than"));
        either.Children.Add(Compare(Sensor(sensor, "oxygen"), NumberValue(20), "Less Than"));
        comp.Automations.Add(Number(comp, If("Air Output", both,
            Device("set_vent_pump_power", "vent_pump", outlet, 1),
            If(null, either, Device("set_vent_pump_power", "vent_pump", outlet, 0), null))));
    }

    #endregion
}
