using Content.Server.Chat.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Shared._VG.Chat;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._VG.Chat;

/// <summary>
///     vg13's messages for joining the round, in place of SS14's (from <c>// VG</c> hooks in the game ticker and
///     <c>JobSystem</c>): the welcome as a MOTD, vg13's one-line job greeting
///     (code/modules/jobs/job_controller.dm), and arrivals said on Common by the Arrivals Announcement Computer
///     (code/modules/mob/new_player/new_player.dm, AnnounceArrival()).
/// </summary>
public sealed partial class VgJoinMessagesSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private RadioSystem _radio = default!;

    /// <summary>
    ///     False: SS14's arrival announcement and "Welcome aboard" line stay off (kept in place behind this flag, so
    ///     upstream merges still see their code).
    /// </summary>
    public static readonly bool Ss14Lines = false;

    private static readonly EntProtoId Announcer = "VgArrivalsAnnouncer";
    private static readonly ProtoId<RadioChannelPrototype> Common = "Common";

    /// <summary>
    ///     The welcome on joining, in goonchat's MOTD style.
    /// </summary>
    public void Motd(ICommonSession session, string text)
    {
        ToOne(session, text, VgChatFormat.Wrap("vg-chat-motd", ("text", FormattedMessage.EscapeText(text))));
    }

    // vg13 uses mind.role_alt_title where there is one.
    private string TitleOf(EntityUid? mob, string jobName)
    {
        return TryComp<Content.Server._VG.Jobs.VgJobTitleComponent>(mob, out var title) ? title.Title : jobName;
    }

    /// <summary>
    ///     vg13's job greeting: "You are the Passenger. Special circumstances may change this."
    /// </summary>
    public void Greet(ICommonSession session, string jobName)
    {
        jobName = TitleOf(session.AttachedEntity, jobName);
        var line = VgChatFormat.Wrap("vg-job-greet", ("job", FormattedMessage.EscapeText(jobName)));
        ToOne(session, Content.Shared._VG.Chat.VgHtml.Plain(line), line);
    }

    /// <summary>
    ///     vg13's arrival announcement, on Common from the Arrivals Announcement Computer.
    /// </summary>
    public void AnnounceArrival(EntityUid mob, string jobName)
    {
        jobName = TitleOf(mob, jobName);
        if (!_prototype.TryIndex(Common, out var channel))
            return;

        var announcer = SpawnAtPosition(Announcer, Transform(mob).Coordinates);
        _radio.SendRadioMessage(announcer,
            Loc.GetString("vg-arrival-announcement", ("name", Name(mob)), ("job", jobName)),
            channel,
            announcer);
        QueueDel(announcer);
    }

    private void ToOne(ICommonSession session, string message, string wrapped)
    {
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, EntityUid.Invalid, false, session.Channel);
    }
}
