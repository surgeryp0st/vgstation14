using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Robust.Shared.Utility;

namespace Content.Client.Examine;

/// <summary>
///     VG: examining prints into chat, as vg13's examine() does (code/game/atoms.dm, human/examine.dm), instead of
///     SS14's tooltip: "That's a wrench." or a mob's "*---------* This is Urist! ... *---------*", then the examine text
///     with SS14's detail panels folded in by the server.
/// </summary>
public sealed partial class ExamineSystem
{
    /// <summary>
    ///     vg13 examine for <paramref name="entity"/>: printed straight away for client-side entities, otherwise when
    ///     the server's text arrives.
    /// </summary>
    private bool VgExamine(EntityUid entity, EntityUid player)
    {
        if (IsClientSide(entity))
        {
            VgPrint(entity, player, GetExamineText(entity, player), knowTarget: true);
        }
        else
        {
            unchecked
            {
                _idCounter += 1;
            }

            RaiseNetworkEvent(new ExamineSystemMessages.RequestExamineInfoMessage(GetNetEntity(entity), _idCounter, false));
        }

        RaiseLocalEvent(entity, new ClientExaminedEvent(entity, player));
        return true;
    }

    /// <summary>
    ///     Prints examine text into chat; always true (the tooltip isn't used).
    /// </summary>
    private bool VgPrint(EntityUid entity, EntityUid player, FormattedMessage text, bool knowTarget)
    {
        var body = text.ToMarkup();
        string line;
        if (!knowTarget || !Exists(entity))
        {
            line = body;
        }
        else
        {
            var name = FormattedMessage.EscapeText(Identity.Name(entity, EntityManager, player));
            if (HasComp<MobStateComponent>(entity))
            {
                line = VgChatFormat.Wrap("vg-examine-mob", ("name", name));
                if (body.Length > 0)
                    line += "\n" + body;
                line += "\n" + VgChatFormat.Wrap("vg-examine-mob-end");
            }
            else
            {
                var icon = $"[vgicon=\"i\" entity={GetNetEntity(entity).Id}] "; // vg13 bicon()
                line = VgChatFormat.Wrap("vg-examine-object", ("icon", icon), ("name", name), ("entity", entity));
                if (body.Length > 0)
                    line += "\n" + body;
            }
        }

        if (line.Length == 0)
            return true;

        var message = new ChatMessage(ChatChannel.Notifications, FormattedMessage.RemoveMarkupPermissive(line), line,
            GetNetEntity(entity), null);
        _userInterfaceManager.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
        return true;
    }
}
