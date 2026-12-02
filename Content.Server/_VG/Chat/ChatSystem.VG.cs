using Content.Shared.Chat;

namespace Content.Server.Chat.Systems;

/// <summary>
///     VG: emote lines that shouldn't set off an emote's sound again.
/// </summary>
public sealed partial class ChatSystem
{
    /// <summary>
    ///     Sends "[name] [action]" as an emote line, without matching it against emote triggers (so "screams!" doesn't
    ///     play a scream), whatever the mob's state.
    /// </summary>
    public void VgEmoteLine(EntityUid source, string action)
    {
        SendEntityEmote(source, action, ChatTransmitRange.Normal, null, checkEmote: false, ignoreActionBlocker: true);
    }
}
