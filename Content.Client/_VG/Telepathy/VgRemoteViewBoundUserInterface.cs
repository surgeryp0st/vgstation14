using Content.Shared._VG.Genetics;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.Telepathy;

/// <summary>vg13 remote view's "Choose the target, from those whose voices you've heard before." list.</summary>
[UsedImplicitly]
public sealed class VgRemoteViewBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DefaultWindow? _window;
    private BoxContainer? _list;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DefaultWindow>();
        _window.Title = Loc.GetString("vg-remote-view-title");
        _window.MinSize = new(260, 120);
        _list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 2 };
        _window.Contents.AddChild(new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _list } });
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not VgRemoteViewBuiState remote || _list == null)
            return;

        _list.RemoveAllChildren();
        _list.AddChild(new Label { Text = Loc.GetString("vg-remote-view-prompt") });
        foreach (var name in remote.Names)
        {
            var button = new Button { Text = name };
            button.OnPressed += _ => SendMessage(new VgRemoteViewSelectMessage(name));
            _list.AddChild(button);
        }

        var own = new Button { Text = Loc.GetString("vg-remote-view-cancel") };
        own.OnPressed += _ => SendMessage(new VgRemoteViewSelectMessage(null));
        _list.AddChild(own);
    }
}
