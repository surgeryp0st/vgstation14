using Content.Server.Chat.Managers;
using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._VG.Chat;

public sealed partial class VgChatLineSystem : SharedVgChatLineSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void ToViewers(EntityUid source, string markup, ChatChannel channel, EntityUid? except = null, EntityUid? alsoExcept = null)
    {
        if (TerminatingOrDeleted(source))
            return;

        // vg13's HTML locale strings may come as they are.
        markup = Content.Shared._VG.Chat.VgHtml.EnsureMarkup(markup);

        var filter = Filter.Empty()
            .AddInRange(_transform.GetMapCoordinates(source), ViewRange, entMan: EntityManager)
            .RemoveWhere(session => session.AttachedEntity is not { } viewer
                                    || viewer == except
                                    || viewer == alsoExcept
                                    || !_examine.InRangeUnOccluded(viewer, source, ViewRange));

        if (filter.Count == 0)
            return;

        _chat.ChatMessageToManyFiltered(filter, channel, Content.Shared._VG.Chat.VgHtml.Plain(markup), markup, source,
            false, true, null);
    }

    public override void ToOne(EntityUid recipient, string markup, ChatChannel channel, EntityUid? source = null)
    {
        if (!TryComp<ActorComponent>(recipient, out var actor))
            return;

        markup = Content.Shared._VG.Chat.VgHtml.EnsureMarkup(markup);

        _chat.ChatMessageToOne(channel, Content.Shared._VG.Chat.VgHtml.Plain(markup), markup, source ?? recipient,
            false, actor.PlayerSession.Channel);
    }
}
