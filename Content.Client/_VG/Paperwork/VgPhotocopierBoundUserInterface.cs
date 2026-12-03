using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Paperwork;
using Robust.Client.UserInterface;

namespace Content.Client._VG.Paperwork;

public sealed class VgPhotocopierBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private VgPhotocopierWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<VgPhotocopierWindow>();
        _window.Action += action => SendMessage(new VgPhotocopierMessage(action));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is VgPhotocopierState cast)
            _window?.Update(cast);
    }
}

/// <summary>vg13 photocopier attack_hand()'s "copier" browser window.</summary>
public sealed class VgPhotocopierWindow : VgBrowserWindow
{
    public event Action<VgPhotocopierAction>? Action;

    public VgPhotocopierWindow() : base(new Vector2(300, 200))
    {
        Title = Loc.GetString("vg-photocopier-title");
    }

    public void Update(VgPhotocopierState state)
    {
        Page.RemoveAllChildren();
        Page.AddChild(Html(Loc.GetString("vg-photocopier-title")));
        if (state.HasPaper)
        {
            Page.AddChild(Link(Loc.GetString("vg-photocopier-remove-paper"), () => Action?.Invoke(VgPhotocopierAction.Remove)));
            if (state.Toner > 0)
            {
                Page.AddChild(Link(Loc.GetString("vg-photocopier-copy"), () => Action?.Invoke(VgPhotocopierAction.Copy)));
                Page.AddChild(Row(Html(Loc.GetString("vg-photocopier-printing", ("copies", state.Copies))),
                    Link("-", () => Action?.Invoke(VgPhotocopierAction.Less)),
                    Link("+", () => Action?.Invoke(VgPhotocopierAction.More))));
            }
        }
        else if (state.Toner > 0)
        {
            Page.AddChild(Html(Loc.GetString("vg-photocopier-insert-paper")));
        }

        Page.AddChild(Html(Loc.GetString("vg-photocopier-toner", ("toner", state.Toner))));
        if (state.Toner <= 0)
            Page.AddChild(Html(Loc.GetString("vg-photocopier-no-toner")));
    }
}
