using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Robust.Shared.Utility;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._VG.Popups;

/// <summary>
///     vg13's visible_message() and to_chat() for predicted code. The player whose client predicts the event sees its
///     message right away; the server shows everyone else theirs and leaves that player out. Messages go into chat, as
///     vg13's do (everyone who can see, for visible ones), and show as SS14 popups too.
/// </summary>
public sealed partial class VgPopupSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;

    /// <summary>
    ///     vg13 visible_message(): <paramref name="self"/> for <paramref name="uid"/>, <paramref name="others"/> for
    ///     everyone else in view. Either can be null.
    /// </summary>
    /// <param name="predictingUser">The player whose client is running this prediction, if any.</param>
    /// <param name="type">The popup's look; by default it follows the line's goonchat class (red for warnings).</param>
    public void Visible(EntityUid uid, string? others, string? self, EntityUid? predictingUser, PopupType? type = null)
    {
        // Callers may pass vg13's HTML locale strings as they are: chat draws them as markup, styled by class.
        others = others == null ? null : VgHtml.EnsureMarkup(others);
        self = self == null ? null : VgHtml.EnsureMarkup(self);
        var popupType = type ?? VgHtml.PopupTypeOf(self ?? others ?? "", PopupType.MediumCaution);

        var othersMarkup = others;
        var selfMarkup = self;

        // Popups draw plain text; the HTML and chat markup in vg13 messages (colour, bold) would show up literally.
        others = others == null ? null : VgHtml.Plain(others);
        self = self == null ? null : VgHtml.Plain(self);

        if (_net.IsClient)
        {
            // Re-predicting a tick (after a server correction) runs the same code again: show it once.
            if (!_timing.IsFirstTimePredicted)
                return;

            _popup.PopupClient(predictingUser == uid ? self : others, uid, predictingUser, popupType);
            if (predictingUser is { } predicting && (predictingUser == uid ? selfMarkup : othersMarkup) is { } line)
                _chatLines.ToOne(predicting, line, ChatChannel.Visual, uid);
            return;
        }

        if (self != null && predictingUser != uid)
        {
            _popup.PopupEntity(self, uid, uid, popupType);
            _chatLines.ToOne(uid, selfMarkup!, ChatChannel.Visual, uid);
        }

        if (others == null)
            return;

        _chatLines.ToViewers(uid, othersMarkup!, ChatChannel.Visual, uid, predictingUser);

        var filter = Filter.PvsExcept(uid);
        if (predictingUser is { } user)
            filter.RemoveWhereAttachedEntity(e => e == user);

        _popup.PopupEntity(others, uid, filter, true, popupType);
    }

    /// <summary>
    ///     vg13 to_chat(): a message only <paramref name="uid"/> sees.
    /// </summary>
    public void Self(EntityUid uid, string message, EntityUid? predictingUser, PopupType? type = null)
    {
        Visible(uid, null, message, predictingUser, type);
    }
}
