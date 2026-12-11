// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._VG.NanoUI;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Atmos;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using VgBrowserWindow = Content.Client._VG.UserInterface.VgBrowserWindow;

namespace Content.Client._VG.Atmos;

public sealed class VgAutomationBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgAutomationWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgAutomationWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Send += message => SendMessage(message);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgAutomationState cast)
            _window?.Update(cast);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        // vg13 "Export": the code in an input() box to copy from.
        if (message is VgAutomationExportMessage export)
        {
            new VgInputTextWindow(Loc.GetString("vg-automation-title"), Loc.GetString("vg-automation-exported"),
                export.Code, true, _ => { }).OpenCentered();
        }
    }
}

/// <summary>vg13 atmos_automation return_text() and each automation's GetText().</summary>
public sealed class VgAutomationWindow : VgBrowserWindow
{
    public event Action<VgAutomationMessage>? Send;

    private VgAutomationState? _state;

    public VgAutomationWindow() : base(new Vector2(600, 640))
    {
    }

    private void Do(string action, int node = 0, string slot = "", int index = 0, string text = "")
    {
        Send?.Invoke(new VgAutomationMessage(action, node, slot, index, text));
    }

    public void Update(VgAutomationState state)
    {
        _state = state;
        Page.RemoveAllChildren();

        Page.AddChild(Row(
            Link(Loc.GetString(state.On ? "vg-automation-running" : "vg-automation-stopped"), () => Do("on"), state.On),
            Html(" | "),
            Link(Loc.GetString("vg-automation-run-once"), () => Do("runonce"))));

        Page.AddChild(Html($"<h2>{Loc.GetString("vg-automation-automations")}</h2>"));
        Page.AddChild(Row(Html("["),
            Link(Loc.GetString("vg-automation-add"), () => ChooseType(VgAutomationReturn.Statement, type => Do("add", 0, "", 0, type))),
            Html("|"),
            Link(Loc.GetString("vg-automation-reset-all"), () => Do("reset")),
            Html("|"),
            Link(Loc.GetString("vg-automation-clear"), () => Confirm("vg-automation-confirm-clear-all", () => Do("remove"))),
            Html("]")));
        Page.AddChild(Row(Html("["),
            Link(Loc.GetString("vg-automation-export"), () => Do("export")),
            Html("|"),
            Link(Loc.GetString("vg-automation-import"), () =>
                new VgInputTextWindow(Title ?? "", Loc.GetString("vg-automation-import-prompt"), "", true,
                    code => Do("import", 0, "", 0, code)).OpenCentered()),
            Html("]")));

        if (state.Automations.Count == 0)
            Page.AddChild(Html($"<i>{Loc.GetString("vg-automation-none")}</i>"));
        foreach (var a in state.Automations)
        {
            Page.AddChild(Rule());
            Page.AddChild(Row(
                Link(a.Label ?? "Unnamed Script", () => new VgInputTextWindow(Title ?? "",
                    Loc.GetString("vg-automation-label-prompt"), a.Label ?? "", false,
                    label => Do("label", a.Id, "", 0, label)).OpenCentered()),
                Html("("),
                Link(Loc.GetString("vg-automation-reset"), () => Do("reset", a.Id)),
                Html("|"),
                Link("×", () => Do("remove", a.Id)),
                Html(")")));
            Page.AddChild(Node(a));
        }

        Page.AddChild(Rule());
        Page.AddChild(Html($"<h2>{Loc.GetString("vg-automation-registers")}</h2>"));
        for (var i = 0; i < state.Registers.Length; i++)
        {
            var number = i + 1;
            var value = Num(state.Registers[i]);
            Page.AddChild(Row(Html(Loc.GetString("vg-automation-register", ("number", number)) + ": "),
                Link(value, () => new VgInputTextWindow(Loc.GetString("vg-automation-register", ("number", number)),
                    Loc.GetString("vg-automation-register-prompt"), value, false,
                    text => Do("register", 0, "", number, text)).OpenCentered())));
        }
    }

    private static string Num(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static Control Indent(Control child)
    {
        child.Margin = new Thickness(20, 0, 0, 0);
        return child;
    }

    private static BoxContainer Column(params Control[] children)
    {
        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        foreach (var child in children)
            column.AddChild(child);
        return column;
    }

    /// <summary>vg13 fmtString(): an unset setting shows as dashes.</summary>
    private static string Fmt(string text)
    {
        return text.Length == 0 ? "-----" : text;
    }

    /// <summary>vg13 GetText(): an automation and what's under it.</summary>
    private Control Node(VgAutomation? a)
    {
        if (a == null)
            return Html("-----");
        switch (a.Type)
        {
            case "and" or "or" or "sum" or "avg":
            {
                var title = a.Type.ToUpperInvariant();
                var column = Column(Row(Html(title + " ("),
                    Link(Loc.GetString("vg-automation-add"), () => ChooseType(VgAutomationReturn.Number,
                        type => Do("add", a.Id, "children", 0, type))),
                    Html(")")));
                AddList(column, a, a.Children.OfType<VgAutomation>().ToList(), "vg-automation-no-statements-evaluate");
                return column;
            }
            case "if_statement":
            {
                var column = Column(
                    Row(Html("<b>IF</b> ("),
                        Link(Loc.GetString("vg-automation-set"), () => ChooseType(VgAutomationReturn.Number,
                            type => Do("set_child", a.Id, "condition", 0, type))),
                        Html("):")),
                    Indent(a.Condition != null ? Node(a.Condition) : Html($"<i>{Loc.GetString("vg-automation-not-set")}</i>")),
                    Row(Html("<b>THEN:</b> ("),
                        Link(Loc.GetString("vg-automation-add"), () => ChooseType(VgAutomationReturn.Statement,
                            type => Do("add", a.Id, "then", 0, type))),
                        Html(")")));
                AddList(column, a, a.Then, "vg-automation-no-statements-run");
                column.AddChild(Row(Html("<b>ELSE:</b> ("),
                    Link(Loc.GetString("vg-automation-add"), () => ChooseType(VgAutomationReturn.Statement,
                        type => Do("add", a.Id, "else", 0, type))),
                    Html(")")));
                AddList(column, a, a.Else, "vg-automation-no-statements-run");
                return column;
            }
            case "compare":
                return Column(
                    Row(Link(Loc.GetString("vg-automation-set-left"), () => SetOperand(a, 0)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(0))),
                    Row(Html(") is "), Link(a.Var("cmp"), () => Choose(Loc.GetString("vg-automation-compare-prompt"),
                            VgAutomationTypes.Comparators, a.Var("cmp"), value => Do("set", a.Id, "cmp", 0, value))),
                        Html(":"), Link(Loc.GetString("vg-automation-set-right"), () => SetOperand(a, 1)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(1))),
                    Html(")"));
            case "binary/add" or "binary/subtract" or "binary/multiply" or "binary/divide" or "binary/modulus":
            {
                var op = a.Type switch
                {
                    "binary/add" => "+",
                    "binary/subtract" => "-",
                    "binary/multiply" => "*",
                    "binary/divide" => "/",
                    _ => "%",
                };
                return Column(
                    Row(Link(Loc.GetString("vg-automation-set-left"), () => SetOperand(a, 0)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(0))),
                    Row(Html($") {op} "), Link(Loc.GetString("vg-automation-set-right"), () => SetOperand(a, 1)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(1))),
                    Html(")"));
            }
            case "static_value":
                return NumberLink(a, "value", "vg-automation-value-prompt");
            case "get_register_data":
                return Column(
                    Row(Html(Loc.GetString("vg-automation-register-get")),
                        Link(Loc.GetString("vg-automation-set-field"), () => SetOperand(a, 0)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(0))), Html(")"));
            case "set_register_data":
                return Column(
                    Row(Html(Loc.GetString("vg-automation-register-set")),
                        Link(Loc.GetString("vg-automation-set-field"), () => SetOperand(a, 0)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(0))),
                    Row(Html(Loc.GetString("vg-automation-register-to")),
                        Link(Loc.GetString("vg-automation-set-field"), () => SetOperand(a, 1)), Html("(")),
                    Indent(Node(a.Children.ElementAtOrDefault(1))), Html(")"));
            case "get_sensor_data":
            {
                var fields = new List<string> { "temperature", "pressure" };
                fields.AddRange(VgAutomationTypes.Gases.Select(g => g.Id));
                return Row(
                    Link(Fmt(a.Var("field")), () => Choose(Loc.GetString("vg-automation-sensor-field-prompt"), fields,
                        a.Var("field"), value => Do("set", a.Id, "field", 0, value))),
                    Html(Loc.GetString("vg-automation-from-sensor")),
                    DeviceLink(a, "sensor", VgAutomationTypes.Sensor));
            }
            case "get_sm_sensor_data":
            {
                var fields = new List<string> { "damage", "instability", "power" };
                return Row(
                    Link(Fmt(a.Var("field")), () => Choose(Loc.GetString("vg-automation-sm-field-prompt"), fields,
                        a.Var("field"), value => Do("set", a.Id, "field", 0, value))),
                    Html(Loc.GetString("vg-automation-from-sm")),
                    DeviceLink(a, "sensor", VgAutomationTypes.Supermatter));
            }
            case "set_injector_power":
                return Row(Html(Loc.GetString("vg-automation-set-injector")), DeviceLink(a, "injector", VgAutomationTypes.Injector),
                    Html(Loc.GetString("vg-automation-power-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_injector_rate":
                return Row(Html(Loc.GetString("vg-automation-set-injector")), DeviceLink(a, "injector", VgAutomationTypes.Injector),
                    Html(Loc.GetString("vg-automation-rate-to")), NumberLink(a, "rate", "vg-automation-rate-prompt"), Html(" L/s."));
            case "set_gas_pump_power":
                return Row(Html(Loc.GetString("vg-automation-set-gas-pump")), DeviceLink(a, "pump", VgAutomationTypes.Pump),
                    Html(Loc.GetString("vg-automation-power-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_gas_pump_pressure":
                return Row(Html(Loc.GetString("vg-automation-set-gas-pump")), DeviceLink(a, "pump", VgAutomationTypes.Pump),
                    Html(Loc.GetString("vg-automation-target-pressure-to")), NumberLink(a, "pressure", "vg-automation-pressure-prompt"), Html(" kPa."));
            case "set_volume_pump_power":
                return Row(Html(Loc.GetString("vg-automation-set-volume-pump")), DeviceLink(a, "pump", VgAutomationTypes.VolumePump),
                    Html(Loc.GetString("vg-automation-power-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_volume_pump_rate":
                return Row(Html(Loc.GetString("vg-automation-set-volume-pump")), DeviceLink(a, "pump", VgAutomationTypes.VolumePump),
                    Html(Loc.GetString("vg-automation-rate-to")), NumberLink(a, "rate", "vg-automation-rate-prompt"), Html(" L/s."));
            case "set_valve_state":
                return Row(Html(Loc.GetString("vg-automation-set-valve")), DeviceLink(a, "valve", VgAutomationTypes.Valve),
                    Html(Loc.GetString("vg-automation-to")), Toggle(a, "state", "open", "closed"), Html("."));
            case "set_tvalve_state":
                return Row(Html(Loc.GetString("vg-automation-set-tvalve")), DeviceLink(a, "valve", VgAutomationTypes.TValve),
                    Html(Loc.GetString("vg-automation-to")), Toggle(a, "state", "go to the side", "go straight"), Html("."));
            case "set_passive_gate_state":
                return Row(Html(Loc.GetString("vg-automation-set-gate")), DeviceLink(a, "gate", VgAutomationTypes.Gate),
                    Html(Loc.GetString("vg-automation-to")), Toggle(a, "state", "open", "closed"), Html("."));
            case "set_cooler_state":
                return Row(Html(Loc.GetString("vg-automation-set-cooler")), DeviceLink(a, "cooler", VgAutomationTypes.Cooler),
                    Html(Loc.GetString("vg-automation-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_conditional_valve_status":
                return Row(Toggle(a, "enable", "Enable", "Disable"), Html(Loc.GetString("vg-automation-cvalve")),
                    DeviceLink(a, "cvalve", VgAutomationTypes.ConditionalValve));
            case "set_emitter_power":
                return Row(Html(Loc.GetString("vg-automation-set-emitter")), DeviceLink(a, "emitter", VgAutomationTypes.Emitter),
                    Html(Loc.GetString("vg-automation-to")), Toggle(a, "on", "on", "off"), Html("."));
            case "set_vent_pump_mode":
                return Row(Html(Loc.GetString("vg-automation-set")), Toggle(a, "vent_type", "Dual-Port", "Unary"),
                    Html(Loc.GetString("vg-automation-vent-pump")), DeviceLink(a, "vent_pump", VgAutomationTypes.Vent),
                    Html(Loc.GetString("vg-automation-mode-to")),
                    Link(a.Var("mode"), () => Choose(Loc.GetString("vg-automation-vent-mode-prompt"), new[] { "siphon", "blow" },
                        a.Var("mode"), value => Do("set", a.Id, "mode", 0, value))),
                    Html("."));
            case "set_vent_pump_power":
                return Row(Html(Loc.GetString("vg-automation-set")), Toggle(a, "mode", "Dual-Port", "Unary"),
                    Html(Loc.GetString("vg-automation-vent-pump")), DeviceLink(a, "vent_pump", VgAutomationTypes.Vent),
                    Html(Loc.GetString("vg-automation-power-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_vent_pump_pressure":
            {
                var dual = a.Number("mode") != 0;
                var column = Column(Row(Html(Loc.GetString("vg-automation-set")), Toggle(a, "mode", "dual-port", "unary"),
                    Html(Loc.GetString("vg-automation-vent-pump")), DeviceLink(a, "vent_pump", VgAutomationTypes.Vent),
                    Html(Loc.GetString("vg-automation-pressure-bounds"))));
                if (dual)
                {
                    column.AddChild(Row(Html(Loc.GetString("vg-automation-internal-out")), PressureLink(a, "intpressureout")));
                    column.AddChild(Row(Html(Loc.GetString("vg-automation-internal-in")), PressureLink(a, "intpressurein")));
                }
                else
                {
                    column.AddChild(Row(Html(Loc.GetString("vg-automation-internal")), PressureLink(a, "intpressureout")));
                }
                column.AddChild(Row(Html(Loc.GetString("vg-automation-external")), PressureLink(a, "extpressure")));
                return column;
            }
            case "set_vent_pressure_checks":
            {
                var dual = a.Number("mode") != 0;
                var checks = (int) a.Number("checks");
                var column = Column(Row(Html(Loc.GetString("vg-automation-set")), Toggle(a, "mode", "dual-port", "unary"),
                    Html(Loc.GetString("vg-automation-vent-pump")), DeviceLink(a, "vent_pump", VgAutomationTypes.Vent),
                    Html(Loc.GetString("vg-automation-pressure-checks"))));
                column.AddChild(Row(Html(Loc.GetString("vg-automation-external")), CheckLink(a, checks, 1)));
                column.AddChild(Row(Html(Loc.GetString(dual ? "vg-automation-internal-in" : "vg-automation-internal")),
                    CheckLink(a, checks, 2)));
                if (dual)
                    column.AddChild(Row(Html(Loc.GetString("vg-automation-internal-out")), CheckLink(a, checks, 4)));
                return column;
            }
            case "set_scrubber_mode":
                return Row(Html(Loc.GetString("vg-automation-set-scrubber")), DeviceLink(a, "scrubber", VgAutomationTypes.Scrubber),
                    Html(Loc.GetString("vg-automation-mode-to")), Toggle(a, "mode", "Scrubbing", "Syphoning"), Html("."));
            case "set_scrubber_power":
                return Row(Html(Loc.GetString("vg-automation-set-scrubber")), DeviceLink(a, "scrubber", VgAutomationTypes.Scrubber),
                    Html(Loc.GetString("vg-automation-power-to")), Toggle(a, "state", "on", "off"), Html("."));
            case "set_scrubber_gasses":
            {
                var column = Column(Row(Html(Loc.GetString("vg-automation-set-scrubber")),
                    DeviceLink(a, "scrubber", VgAutomationTypes.Scrubber), Html(Loc.GetString("vg-automation-to-scrub"))));
                foreach (var (id, shortName) in VgAutomationTypes.Gases)
                    column.AddChild(Indent(Row(Html(shortName + " ("), Toggle(a, "gas:" + id, "on", "off"), Html(")"))));
                return column;
            }
        }
        return Html(a.Type);
    }

    /// <summary>The items of a list (AND, THEN, ...) each with its Reset and × links.</summary>
    private void AddList(BoxContainer column, VgAutomation parent, List<VgAutomation> items, string empty)
    {
        if (items.Count == 0)
        {
            column.AddChild(Indent(Html($"<i>{Loc.GetString(empty)}</i>")));
            return;
        }
        foreach (var item in items)
        {
            var id = item.Id;
            column.AddChild(Indent(Column(
                Row(Html("• ["), Link(Loc.GetString("vg-automation-reset"), () => Do("reset", id)), Html("|"),
                    Link("×", () => Confirm("vg-automation-confirm-remove", () => Do("remove", id))), Html("]")),
                Indent(Node(item)))));
        }
    }

    private void SetOperand(VgAutomation a, int index)
    {
        ChooseType(VgAutomationReturn.Number, type => Do("set_child", a.Id, "children", index, type));
    }

    private Button Toggle(VgAutomation a, string var, string on, string off)
    {
        var state = a.Number(var) != 0;
        return Link(state ? on : off, () => Do("set", a.Id, var, 0, state ? "0" : "1"));
    }

    private Button CheckLink(VgAutomation a, int checks, int bit)
    {
        var enabled = (checks & bit) != 0;
        return Link(Loc.GetString(enabled ? "vg-automation-enabled" : "vg-automation-disabled"),
            () => Do("set", a.Id, "checks", 0, (checks ^ bit).ToString(CultureInfo.InvariantCulture)));
    }

    private Button NumberLink(VgAutomation a, string var, string prompt)
    {
        return Link(a.Var(var), () => new VgInputTextWindow(Title ?? "", Loc.GetString(prompt), a.Var(var), false,
            value => Do("set", a.Id, var, 0, value.Trim())).OpenCentered());
    }

    private Button PressureLink(VgAutomation a, string var)
    {
        var value = a.Var(var);
        return Link(value == "0" ? "-----" : value, () => new VgInputTextWindow(Title ?? "",
            Loc.GetString("vg-automation-bound-prompt"), value, false,
            text => Do("set", a.Id, var, 0, text.Trim())).OpenCentered());
    }

    /// <summary>vg13's device pickers: the id_tags of that kind of device.</summary>
    private Button DeviceLink(VgAutomation a, string var, string kind)
    {
        return Link(Fmt(a.Var(var)), () =>
        {
            var tags = _state?.Devices.GetValueOrDefault(kind) ?? new List<string>();
            Choose(Loc.GetString("vg-automation-device-prompt-" + kind.Replace('_', '-')), tags, a.Var(var),
                value => Do("set", a.Id, var, 0, value));
        });
    }

    private void Choose(string question, IReadOnlyList<string> choices, string current, Action<string> chosen)
    {
        new VgInputListWindow(Title ?? "", question, choices, choices.ToList().IndexOf(current),
            index => chosen(choices[index])).OpenCentered();
    }

    /// <summary>vg13 selectValidChildFor(): the automations of the kind that fits, by name.</summary>
    private void ChooseType(VgAutomationReturn returns, Action<string> chosen)
    {
        var types = VgAutomationTypes.All.Where(t => t.Returns == returns).ToList();
        new VgInputListWindow(Loc.GetString("vg-automation-automations"), Loc.GetString("vg-automation-select-new"),
            types.Select(t => t.Name).ToList(), -1, index => chosen(types[index].Path)).OpenCentered();
    }

    /// <summary>vg13 alert(..., "Yes", "No").</summary>
    private void Confirm(string question, Action yes)
    {
        var choices = new[] { Loc.GetString("vg-automation-yes"), Loc.GetString("vg-automation-no") };
        new VgInputListWindow(Loc.GetString("vg-automation-automations"), Loc.GetString(question), choices, 1,
            index =>
            {
                if (index == 0)
                    yes();
            }).OpenCentered();
    }
}
