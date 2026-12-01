using Content.Shared.Chat;

namespace Content.Shared._VG.Chat;

/// <summary>
///     vg13's say prefixes (code/modules/mob/living/say.dm department_radio_keys) on top of SS14's: <c>#</c> works like
///     <c>:</c> and <c>.</c> for radio keys, <c>:w</c> whispers and <c>:o</c> talks on Common. Rewritten into SS14's own
///     prefixes before the chat input reads them.
/// </summary>
public static class VgChatPrefixes
{
    public static string Normalize(string text)
    {
        if (text.Length < 2)
            return text;

        var mark = text[0];
        var key = char.ToLowerInvariant(text[1]);

        // "#" only counts before a letter (or "-") key followed by a space or nothing, so "#1" or "#hashtag" stay plain.
        if (mark == '#' && (text.Length > 2 && !char.IsWhiteSpace(text[2]) || !char.IsLetter(key) && key != '-'))
            return text;

        if (mark is not (SharedChatSystem.RadioChannelPrefix or SharedChatSystem.RadioChannelAltPrefix or '#'))
            return text;

        return key switch
        {
            'w' => SharedChatSystem.WhisperPrefix + text[2..].TrimStart(),
            'o' => SharedChatSystem.RadioCommonPrefix + text[2..],
            _ when mark == '#' => SharedChatSystem.RadioChannelPrefix + text[1..],
            _ => text,
        };
    }
}
