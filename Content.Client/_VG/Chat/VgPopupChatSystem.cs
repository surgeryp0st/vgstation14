using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     vg13 prints its messages in chat, so popups shown to this player go there too (<see cref="VgCCVars.PopupsToChat"/>),
///     and the floating popups themselves can be turned off (<see cref="VgCCVars.ShowPopups"/>). Called from
///     <c>// VG</c> hooks in the client <c>PopupSystem</c>.
/// </summary>
/// <remarks>
///     vg's own messages already reach chat (<see cref="SharedVgChatLineSystem"/>, with vg13's view range), and the
///     popup and its chat line can arrive in either order, so a copied popup waits a moment and is dropped if the
///     same text came through chat.
/// </remarks>
public sealed partial class VgPopupChatSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(2);

    private readonly List<(string Text, PopupType Type, TimeSpan Time)> _pending = new();
    private readonly List<(string Text, TimeSpan Time)> _recentChat = new();
    private bool _subscribed;

    /// <summary>
    ///     A popup the client is about to show. Returns false if popups are turned off and it shouldn't be drawn.
    /// </summary>
    public bool OnPopup(string message, PopupType type, MapCoordinates? where)
    {
        EnsureSubscribed();

        if (_cfg.GetCVar(VgCCVars.PopupsToChat) && InView(where))
            _pending.Add((message, type, _timing.RealTime));

        return _cfg.GetCVar(VgCCVars.ShowPopups);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_pending.Count == 0)
            return;

        var now = _timing.RealTime;
        _recentChat.RemoveAll(c => now - c.Time > DuplicateWindow);

        for (var i = 0; i < _pending.Count; i++)
        {
            var (text, type, time) = _pending[i];
            if (now - time < Hold)
                continue;

            _pending.RemoveAt(i--);
            if (_recentChat.Exists(c => c.Text == text))
                continue;

            var markup = VgChatFormat.Wrap(IsWarning(type) ? "vg-chat-popup-warning" : "vg-chat-popup",
                ("message", FormattedMessage.EscapeText(text)));
            var message = new ChatMessage(ChatChannel.Visual, text, markup, NetEntity.Invalid, null);
            _ui.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
        }
    }

    private void EnsureSubscribed()
    {
        if (_subscribed)
            return;

        _subscribed = true;
        _ui.GetUIController<ChatUIController>().MessageAdded += msg => _recentChat.Add((msg.Message, _timing.RealTime));
    }

    /// <summary>
    ///     Cursor popups are always for this player; world ones only within vg13's view of them.
    /// </summary>
    private bool InView(MapCoordinates? where)
    {
        if (where is not { } coords)
            return true;

        if (_player.LocalEntity is not { } player)
            return false;

        var own = _transform.GetMapCoordinates(player);
        return own.MapId == coords.MapId &&
               (own.Position - coords.Position).Length() <= SharedVgChatLineSystem.ViewRange;
    }

    private static bool IsWarning(PopupType type)
    {
        return type is PopupType.SmallCaution or PopupType.MediumCaution or PopupType.LargeCaution;
    }
}
