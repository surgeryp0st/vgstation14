// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Engine;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Engine;

public sealed class VgParticleAcceleratorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgParticleAcceleratorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgParticleAcceleratorWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Action += action => SendMessage(new VgParticleAcceleratorMessage(action));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgParticleAcceleratorState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 control_box interact(): "pacontrol", 420x500.</summary>
public sealed class VgParticleAcceleratorWindow : VgBrowserWindow
{
    public event Action<VgParticleAcceleratorAction>? Action;

    public VgParticleAcceleratorWindow() : base(new Vector2(420, 500))
    {
    }

    public void Update(VgParticleAcceleratorState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html($"<h3>{Loc.GetString("vg-pa-ui-status")}</h3>"));
        if (!state.Assembled)
        {
            Page.AddChild(Html(Loc.GetString("vg-pa-ui-missing")));
            Page.AddChild(Row(Link(Loc.GetString("vg-pa-ui-scan"), () => Action?.Invoke(VgParticleAcceleratorAction.Scan))));
            return;
        }

        Page.AddChild(Html(Loc.GetString("vg-pa-ui-ready")));
        Page.AddChild(Html(Loc.GetString(state.Active ? "vg-pa-ui-power-on" : "vg-pa-ui-power-off")));
        Page.AddChild(Row(Link(Loc.GetString("vg-pa-ui-toggle"), () => Action?.Invoke(VgParticleAcceleratorAction.TogglePower))));
        Page.AddChild(Row(
            Html(Loc.GetString("vg-pa-ui-strength", ("strength", state.Strength))),
            Link("--", () => Action?.Invoke(VgParticleAcceleratorAction.StrengthDown)),
            Link("++", () => Action?.Invoke(VgParticleAcceleratorAction.StrengthUp))));
    }
}
