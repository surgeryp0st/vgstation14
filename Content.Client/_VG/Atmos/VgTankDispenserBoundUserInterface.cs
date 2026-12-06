using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Atmos;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Atmos;

public sealed class VgTankDispenserBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgTankDispenserWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgTankDispenserWindow>();
        _window.Take += plasma => SendMessage(new VgTankDispenserTakeMessage(plasma));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgTankDispenserState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 tank dispenser attack_hand(): "Tank Storage Unit Contents", 300x100.</summary>
public sealed class VgTankDispenserWindow : VgBrowserWindow
{
    public event Action<bool>? Take;

    public VgTankDispenserWindow() : base(new Vector2(300, 100))
    {
        Title = Loc.GetString("vg-tank-dispenser-title");
    }

    public void Update(VgTankDispenserState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Line("vg-tank-dispenser-oxygen", state.Oxygen, false));
        Page.AddChild(Line("vg-tank-dispenser-plasma", state.Plasma, true));
    }

    private Robust.Client.UserInterface.Control Line(string label, int count, bool plasma)
    {
        var text = Html(Loc.GetString(label, ("count", count)));
        return count > 0
            ? Row(text, Link(Loc.GetString("vg-tank-dispenser-dispense"), () => Take?.Invoke(plasma)))
            : Row(text, Html(Loc.GetString("vg-tank-dispenser-empty")));
    }
}
