// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Engine;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Engine;

public sealed class VgTegBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgTegWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgTegWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgTegState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13's TEG panel (tgui TEG.tsx, 560x240): the output, then each circulator's flow and gases.</summary>
public sealed class VgTegWindow : VgBrowserWindow
{
    public VgTegWindow() : base(new Vector2(560, 260))
    {
    }

    public void Update(VgTegState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html($"<b>{Loc.GetString("vg-teg-ui-output")}:</b> {state.Output}"));
        Circulator(state.First, state.Vertical ? "vg-teg-ui-top" : "vg-teg-ui-left");
        Circulator(state.Second, state.Vertical ? "vg-teg-ui-bottom" : "vg-teg-ui-right");
    }

    private void Circulator(VgCirculatorReading? reading, string title)
    {
        if (reading == null)
            return;
        Page.AddChild(Rule());
        Page.AddChild(Html($"<h3>{Loc.GetString(title)}</h3>"));
        Page.AddChild(Html($"{Loc.GetString("vg-teg-ui-flow")}: {reading.FlowCap}%"));
        Page.AddChild(Html($"{Loc.GetString("vg-teg-ui-in-pressure")}: {reading.InPressure} kPa"));
        Page.AddChild(Html($"{Loc.GetString("vg-teg-ui-in-temp")}: {reading.InTemp} K"));
        Page.AddChild(Html($"{Loc.GetString("vg-teg-ui-out-pressure")}: {reading.OutPressure} kPa"));
        Page.AddChild(Html($"{Loc.GetString("vg-teg-ui-out-temp")}: {reading.OutTemp} K"));
    }
}
