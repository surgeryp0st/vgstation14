// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Client._VG.NanoUI;
using Content.Client.Lobby.UI;
using Robust.Client.UserInterface;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby;

public sealed partial class LobbyUIController
{
    private VgBrowserWindow? _vgSetupWindow;

    /// <summary>
    ///     vg13's "Character Setup" window (preferences_ui.dm ShowChoices(): a 680x720 browser window), over the lobby.
    ///     Changes that weren't saved are still there when it is opened again, as in vg13.
    /// </summary>
    public void VgOpenCharacterSetup()
    {
        if (_vgSetupWindow is { IsOpen: true } open)
        {
            open.MoveToFront();
            return;
        }

        if (_profileEditor is not { Profile: not null, IsDirty: true })
            ReloadCharacterSetup();
        if (_profileEditor is not { } editor)
            return;

        var view = editor.VgSetup;
        view.Orphan();

        var height = MathF.Min(720, UIManager.RootControl.Size.Y - 20);
        var window = new VgBrowserWindow
        {
            Title = Loc.GetString("vg-prefs-title"),
            MinSize = new Vector2(680, 300),
            SetSize = new Vector2(680, height),
        };
        window.Contents.AddChild(view);
        window.OnClose += () =>
        {
            view.ClosePopups();
            if (_vgSetupWindow == window)
                _vgSetupWindow = null;
        };
        _vgSetupWindow = window;
        view.Fill(editor);
        window.OpenCentered();
    }

    public void VgCloseCharacterSetup()
    {
        _vgSetupWindow?.Close();
    }

    /// <summary>SS14's editor, for what vg13's window doesn't have.</summary>
    public void VgOpenSs14Editor()
    {
        VgCloseCharacterSetup();
        if (_stateManager.CurrentState is LobbyState lobby)
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
    }
}
