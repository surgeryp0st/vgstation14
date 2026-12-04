using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Kitchen;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Kitchen;

public sealed class VgMicrowaveBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgMicrowaveWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgMicrowaveWindow>();
        _window.Action += action => SendMessage(new VgMicrowaveActionMessage(action));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgMicrowaveState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 microwave interact(): "Microwave Controls".</summary>
public sealed class VgMicrowaveWindow : VgBrowserWindow
{
    public event Action<VgMicrowaveAction>? Action;

    public VgMicrowaveWindow() : base(new Vector2(350, 350))
    {
        Title = Loc.GetString("vg-microwave-title");
    }

    public void Update(VgMicrowaveState state)
    {
        Page.RemoveAllChildren();
        switch (state.Status)
        {
            case VgMicrowaveStatus.Broken:
                Page.AddChild(Html(Loc.GetString("vg-microwave-ui-broken")));
                return;
            case VgMicrowaveStatus.Operating:
                Page.AddChild(Html(Loc.GetString("vg-microwave-ui-operating")));
                return;
            case VgMicrowaveStatus.Dirty:
                Page.AddChild(Html(Loc.GetString("vg-microwave-ui-dirty")));
                return;
        }

        if (state.Contents.Count == 0)
        {
            Page.AddChild(Html(Loc.GetString("vg-microwave-ui-empty")));
        }
        else
        {
            Page.AddChild(Html(Loc.GetString("vg-microwave-ui-ingredients")));
            foreach (var line in state.Contents)
                Page.AddChild(Markup(line));
            Page.AddChild(Rule());
            if (state.ScanningPower >= 2)
            {
                if (state.Expected != null)
                    Page.AddChild(Html(Loc.GetString("vg-microwave-ui-expected", ("result", state.Expected))));
                else
                {
                    Page.AddChild(Html(Loc.GetString("vg-microwave-ui-no-recipe")));
                    if (state.Hazard)
                        Page.AddChild(Html(Loc.GetString("vg-microwave-ui-hazard")));
                }
            }
        }

        if (state.ScanningPower >= 2)
            Page.AddChild(Link(Loc.GetString(state.AutoMake ? "vg-microwave-ui-auto-off" : "vg-microwave-ui-auto-on"), () => Action?.Invoke(VgMicrowaveAction.ToggleAuto)));
        Page.AddChild(Link(Loc.GetString("vg-microwave-ui-cook"), () => Action?.Invoke(VgMicrowaveAction.Cook)));
        Page.AddChild(Link(Loc.GetString("vg-microwave-ui-dispose"), () => Action?.Invoke(VgMicrowaveAction.Dispose)));
        Page.AddChild(Link(Loc.GetString(state.ReagentDisposal ? "vg-microwave-ui-disposal-off" : "vg-microwave-ui-disposal-on"),
            () => Action?.Invoke(VgMicrowaveAction.ToggleReagentDisposal)));
    }

    private static Robust.Client.UserInterface.Controls.RichTextLabel Markup(string markup)
    {
        var label = new Robust.Client.UserInterface.Controls.RichTextLabel();
        label.SetMessage(Robust.Shared.Utility.FormattedMessage.FromMarkupPermissive($"[color=white]{markup}[/color]"));
        return label;
    }
}
