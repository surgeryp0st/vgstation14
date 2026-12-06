using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Doors;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Doors;

public sealed class VgAirlockControllerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgAirlockControllerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgAirlockControllerWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Command += command => SendMessage(new VgAirlockControllerCommandMessage(command));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgAirlockControllerState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 simple_airlock_console.tmpl and advanced_airlock_console.tmpl, 470x290.</summary>
public sealed class VgAirlockControllerWindow : VgBrowserWindow
{
    public event Action<string>? Command;

    public VgAirlockControllerWindow() : base(new Vector2(470, 290))
    {
    }

    /// <summary>vg13's bar classes: bad outside 80-120 kPa, average outside 95-110.</summary>
    private static string PressureClass(int kpa)
    {
        if (kpa < 80 || kpa > 120)
            return "bad";
        return kpa < 95 || kpa > 110 ? "average" : "good";
    }

    private static Control Pressure(string label, int kpa)
    {
        return Html($"{Loc.GetString(label)} <span class='{PressureClass(kpa)}'>" +
                    $"{Loc.GetString("vg-airlock-controller-kpa", ("pressure", kpa))}</span>");
    }

    private Button Button(string text, string command, bool disabled = false, bool darkRed = false)
    {
        var button = Link(Loc.GetString(text), () => Command?.Invoke(command), darkRed);
        button.Disabled = disabled;
        return button;
    }

    public void Update(VgAirlockControllerState state)
    {
        Page.RemoveAllChildren();
        if (state.Advanced)
            Page.AddChild(Pressure("vg-airlock-controller-external", state.External));
        Page.AddChild(Pressure("vg-airlock-controller-chamber", state.Chamber));
        if (state.Advanced)
            Page.AddChild(Pressure("vg-airlock-controller-internal", state.Internal));
        Page.AddChild(Rule());

        Page.AddChild(Row(
            Button("vg-airlock-controller-cycle-exterior", "cycle_ext", state.Processing),
            Button("vg-airlock-controller-cycle-interior", "cycle_int", state.Processing)));
        // The simple console warns (red) when forcing a door would open the airlock both ways.
        Page.AddChild(Row(
            Button("vg-airlock-controller-force-exterior", "force_ext", darkRed: !state.Advanced && state.InteriorOpen),
            Button("vg-airlock-controller-force-interior", "force_int", darkRed: !state.Advanced && state.ExteriorOpen)));

        var toggles = new List<Control>();
        if (state.Advanced)
            toggles.Add(Toggle("vg-airlock-controller-purge", "purge", state.Purge, state.Processing));
        toggles.Add(Toggle("vg-airlock-controller-secure", "secure", state.Secure, state.Processing));
        Page.AddChild(Row(toggles.ToArray()));

        Page.AddChild(Row(Button("vg-airlock-controller-abort", "abort", !state.Processing, state.Processing)));
    }

    /// <summary>A vg13 link that shows its setting (linkOn) by its label.</summary>
    private Button Toggle(string text, string command, bool on, bool disabled)
    {
        var button = Button(text, command, disabled);
        button.Text = $"{(on ? "[x]" : "[ ]")} {button.Text}";
        return button;
    }
}
