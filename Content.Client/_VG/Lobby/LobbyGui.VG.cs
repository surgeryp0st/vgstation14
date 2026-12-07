using Content.Client._VG.Lobby;
using Robust.Client.UserInterface;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class LobbyGui
{
    public VgLobbyView VgView { get; private set; } = default!;

    /// <summary>
    ///     Turns SS14's lobby into vg13's: the title screen and options in the game area, status and chat on the right.
    ///     SS14's own controls stay in the tree, hidden, as its code still updates them.
    /// </summary>
    private void SetupVgLobby()
    {
        VgView = new VgLobbyView(() => UserInterfaceManager.GetUIController<LobbyUIController>().VgOpenCharacterSetup());
        DefaultState.AddChild(VgView);
        VgView.SetPositionFirst(); // under the vote popups

        Background.Visible = false;
        LeftSideTop.Visible = false;
        DevInfoBanner.Parent!.Visible = false;
        CollapseButton.Visible = false;

        // Of the right column, keep the buttons (ahelp, votes, options, leave) and the chat.
        var column = Chat.Parent!;
        foreach (var child in column.Children)
        {
            child.Visible = child == Chat || child == OptionsButton.Parent;
        }

        column.AddChild(VgView.Status);
        VgView.Status.SetPositionInParent(Chat.GetPositionInParent());
    }
}
