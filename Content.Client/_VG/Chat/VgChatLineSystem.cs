using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

public sealed partial class VgChatLineSystem : SharedVgChatLineSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override void ToViewers(EntityUid source, string markup, ChatChannel channel, EntityUid? except = null, EntityUid? alsoExcept = null)
    {
    }

    public override void ToOne(EntityUid recipient, string markup, ChatChannel channel, EntityUid? source = null)
    {
        if (recipient != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        markup = Content.Shared._VG.Chat.VgHtml.EnsureMarkup(markup);
        var message = new ChatMessage(channel, Content.Shared._VG.Chat.VgHtml.Plain(markup), markup,
            GetNetEntity(source ?? recipient), null);
        _ui.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
    }
}
