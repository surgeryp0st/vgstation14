using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Atmos;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.Atmos;

public sealed class VgPortablePumpBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgPortablePumpWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgPortablePumpWindow>();
        _window.Power += () => SendMessage(new VgPortablePumpPowerMessage());
        _window.Direction += () => SendMessage(new VgPortablePumpDirectionMessage());
        _window.Eject += () => SendMessage(new VgPortablePumpEjectMessage());
        _window.Adjust += diff => SendMessage(new VgPortablePumpAdjustMessage(diff));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgPortablePumpState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 portpump.tmpl: "Portable Pump", 480x400.</summary>
public sealed class VgPortablePumpWindow : VgBrowserWindow
{
    public event Action? Power;
    public event Action? Direction;
    public event Action? Eject;
    public event Action<float>? Adjust;

    private static readonly float[] Steps = [-1000, -100, -10, -1, 1, 10, 100, 1000];

    public VgPortablePumpWindow() : base(new Vector2(480, 400))
    {
        Title = Loc.GetString("vg-portable-pump-title");
    }

    public void Update(VgPortablePumpState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-portable-pump-status")));
        Page.AddChild(Html(Loc.GetString("vg-portable-pump-pressure", ("pressure", MathF.Round(state.Pressure)))));
        Page.AddChild(Html(Loc.GetString(state.Port ? "vg-portable-pump-port-connected" : "vg-portable-pump-port-disconnected")));

        Page.AddChild(Html(Loc.GetString("vg-portable-pump-holding")));
        if (state.TankName is { } tank)
        {
            Page.AddChild(Row(Html(Loc.GetString("vg-portable-pump-tank-label", ("name", tank))),
                Link(Loc.GetString("vg-portable-pump-eject"), () => Eject?.Invoke())));
            Page.AddChild(Html(Loc.GetString("vg-portable-pump-pressure", ("pressure", MathF.Round(state.TankPressure)))));
        }
        else
        {
            Page.AddChild(Html(Loc.GetString("vg-portable-pump-no-tank")));
        }

        Page.AddChild(Html(Loc.GetString("vg-portable-pump-regulator")));
        Page.AddChild(Html(Loc.GetString("vg-portable-pump-target")));
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        foreach (var step in Steps)
        {
            if (step == 1)
                row.AddChild(Html(Loc.GetString("vg-portable-pump-target-value", ("pressure", MathF.Round(state.Target)))));
            var link = Link(step < 0 ? "-" : "+", () => Adjust?.Invoke(step));
            link.Disabled = step < 0 ? state.Target <= 0 : state.Target >= state.Max;
            row.AddChild(link);
        }
        Page.AddChild(row);

        Page.AddChild(Row(Html(Loc.GetString("vg-portable-pump-power")),
            Toggle("vg-portable-pump-on", state.On, Power), Toggle("vg-portable-pump-off", !state.On, Power)));
        Page.AddChild(Row(Html(Loc.GetString("vg-portable-pump-direction")),
            Toggle("vg-portable-pump-out", state.Out, Direction), Toggle("vg-portable-pump-in", !state.Out, Direction)));
    }

    /// <summary>A nanoUI link pair: the selected one is greyed out, the other flips the setting.</summary>
    private static Button Toggle(string text, bool selected, Action? onPressed)
    {
        var link = Link(Loc.GetString(text), () => onPressed?.Invoke());
        link.Disabled = selected;
        return link;
    }
}
