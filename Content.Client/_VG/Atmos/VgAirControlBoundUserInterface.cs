using System.Globalization;
using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Atmos;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Atmos;

public sealed class VgAirControlBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgAirControlWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgAirControlWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Command += (command, value) => SendMessage(new VgAirControlMessage(command, value));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgAirControlState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 general_air_control return_text() and large_tank_control's Tank Control System.</summary>
public sealed class VgAirControlWindow : VgBrowserWindow
{
    public event Action<string, float>? Command;

    private VgAirControlState? _state;

    /// <summary>While a number is being typed, updates wait.</summary>
    private bool _prompting;

    public VgAirControlWindow() : base(new Vector2(420, 480))
    {
    }

    private static string Num(float value)
    {
        return value.ToString("0.#", CultureInfo.InvariantCulture);
    }

    public void Update(VgAirControlState state)
    {
        _state = state;
        if (_prompting)
            return;

        Page.RemoveAllChildren();
        Page.AddChild(Html($"<h1>{Title}</h1>"));
        Page.AddChild(Html(Loc.GetString("vg-air-control-sensor-data")));
        if (state.Sensors.Count == 0)
            Page.AddChild(Html(Loc.GetString("vg-air-control-no-sensors")));

        foreach (var sensor in state.Sensors)
        {
            Page.AddChild(Html($"<b>{sensor.Name}</b>"));
            if (!sensor.Found)
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-not-found", ("name", sensor.Name))));
                Page.AddChild(Rule());
                continue;
            }
            if (sensor.Pressure is { } pressure)
                Page.AddChild(Html(Loc.GetString("vg-air-control-pressure", ("value", Num(pressure)))));
            if (sensor.Temperature is { } temperature)
                Page.AddChild(Html(Loc.GetString("vg-air-control-temperature", ("value", Num(temperature)))));
            if (sensor.Gases.Count > 0)
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-composition")));
                foreach (var gas in sensor.Gases)
                {
                    Page.AddChild(Html($"  • {Num(gas.Percent)}% {gas.Gas}"));
                }
            }
            Page.AddChild(Rule());
        }

        if (!state.TankControl)
            return;

        Page.AddChild(Html(Loc.GetString("vg-air-control-tank-control")));
        if (state.Input.Tagged)
        {
            if (state.Input.Found)
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-input")));
                Page.AddChild(Row(Html(Loc.GetString("vg-air-control-state")),
                    Link(Loc.GetString(state.Input.Power ? "vg-air-control-injecting" : "vg-air-control-on-hold"),
                        () => Command?.Invoke("in_toggle_injector", 0f))));
                Page.AddChild(Row(Html(Loc.GetString("vg-air-control-rate")),
                    Link(Num(state.Input.Setting), () => Prompt("vg-air-control-rate-prompt", "in_set_rate")),
                    Html(Loc.GetString("vg-air-control-rate-unit"))));
            }
            else
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-no-input")));
            }
        }
        if (state.Output.Tagged)
        {
            if (state.Output.Found)
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-output")));
                Page.AddChild(Row(Html(Loc.GetString("vg-air-control-state")),
                    Link(Loc.GetString(state.Output.Power ? "vg-air-control-open" : "vg-air-control-on-hold"),
                        () => Command?.Invoke("out_toggle_power", 0f))));
                Page.AddChild(Row(Html(Loc.GetString("vg-air-control-max-output")),
                    Link(Num(state.Output.Setting), () => Prompt("vg-air-control-pressure-prompt", "out_set_pressure")),
                    Html(Loc.GetString("vg-air-control-kpa"))));
            }
            else
            {
                Page.AddChild(Html(Loc.GetString("vg-air-control-no-output")));
            }
        }
    }

    /// <summary>vg13's input() box for a number.</summary>
    private void Prompt(string text, string command)
    {
        _prompting = true;
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString(text)));
        var edit = new LineEdit { HorizontalExpand = true };
        Page.AddChild(edit);

        void Done()
        {
            _prompting = false;
            if (_state != null)
                Update(_state);
        }

        void Submit()
        {
            if (float.TryParse(edit.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                Command?.Invoke(command, value);
            Done();
        }

        edit.OnTextEntered += _ => Submit();
        Page.AddChild(Row(Link(Loc.GetString("vg-air-control-ok"), Submit),
            Link(Loc.GetString("vg-air-control-cancel"), Done)));
        edit.GrabKeyboardFocus();
    }
}
