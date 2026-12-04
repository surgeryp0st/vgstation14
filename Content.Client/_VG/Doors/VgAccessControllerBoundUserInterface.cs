using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Doors;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Doors;

public sealed class VgAccessControllerBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgAccessControllerWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgAccessControllerWindow>();
        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        _window.Command += command => SendMessage(new VgAccessControllerCommandMessage(command));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgAccessControllerState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 door_access_console.tmpl, 330x220.</summary>
public sealed class VgAccessControllerWindow : VgBrowserWindow
{
    public event Action<string>? Command;

    public VgAccessControllerWindow() : base(new Vector2(330, 220))
    {
    }

    public void Update(VgAccessControllerState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-access-controller-exterior",
            ("status", Loc.GetString(state.ExteriorOpen ? "vg-access-controller-open" : "vg-access-controller-locked")))));
        Page.AddChild(Html(Loc.GetString("vg-access-controller-interior",
            ("status", Loc.GetString(state.InteriorOpen ? "vg-access-controller-open" : "vg-access-controller-locked")))));
        Page.AddChild(Rule());
        Page.AddChild(Row(
            state.ExteriorOpen
                ? Link(Loc.GetString("vg-access-controller-lock-exterior"), () => Command?.Invoke("force_ext"))
                : Link(Loc.GetString("vg-access-controller-cycle-exterior"), () => Command?.Invoke("cycle_ext_door")),
            state.InteriorOpen
                ? Link(Loc.GetString("vg-access-controller-lock-interior"), () => Command?.Invoke("force_int"))
                : Link(Loc.GetString("vg-access-controller-cycle-interior"), () => Command?.Invoke("cycle_int_door"))));
    }
}
