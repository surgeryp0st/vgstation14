using Content.Shared._VG.Implants;
using Content.Shared.Chat;

namespace Content.Server.Chat.Systems;

/// <summary>
///     VG: emote lines that shouldn't set off an emote's sound again, and vg13's emote keys.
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

    /// <summary>
    ///     vg13 emote(act): a typed emote that is one of vg13's keys (<c>*pale</c>) shows vg13's text for it. Returns
    ///     the key.
    /// </summary>
    private string? VgEmoteKey(ref string action)
    {
        var typed = action.Trim().TrimEnd('.', '!', '?').ToLowerInvariant();
        if (!VgEmotes.Keys.TryGetValue(typed, out var key))
            return null;

        action = Loc.GetString($"vg-emote-{key.Replace('_', '-')}");
        return key;
    }

    private void VgRaiseEmote(EntityUid source, string key)
    {
        var ev = new VgEmoteEvent(key);
        RaiseLocalEvent(source, ref ev);
    }
}
