namespace Content.Shared._VG.Chat;

/// <summary>
///     Builds chat lines from vg13-HTML locale strings (Resources/Locale/en-US/_VG/chat/chat.ftl). String arguments are
///     inserted after the HTML is converted, so they must already be SS14 markup: escaped text
///     (<c>FormattedMessage.EscapeText</c>) or markup SS14 built, such as a clickable name. Other arguments (entities,
///     numbers) go to the locale string as they are, for its functions and selectors.
/// </summary>
public static class VgChatFormat
{
    // Private-use characters: nothing escapes or converts them.
    private const char Open = '';
    private const char Close = '';

    public static string Wrap(string key, params (string Name, object Value)[] args)
    {
        return WrapSpeech(key, null, args);
    }

    /// <summary>
    ///     A speech line with vg13's message_classes (datum/speech, OnSay()) added to its <c>message</c> span, such as
    ///     <c>sans</c> for the wacky gene. Classes are plain words: they go into the HTML before it's converted.
    /// </summary>
    public static string WrapSpeech(string key, IReadOnlyCollection<string>? messageClasses, params (string Name, object Value)[] args)
    {
        var values = new List<string>();
        var locArgs = new (string, object)[args.Length];
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].Value is string s)
            {
                locArgs[i] = (args[i].Name, $"{Open}{values.Count}{Close}");
                values.Add(s);
            }
            else
            {
                locArgs[i] = args[i];
            }
        }

        var html = Loc.GetString(key, locArgs);
        if (messageClasses is { Count: > 0 })
        {
            var classes = string.Join(' ', messageClasses);
            html = html.Replace("class='message'", $"class='message {classes}'").Replace("class='message whisper'", $"class='message whisper {classes}'");
        }

        var markup = VgHtml.ToMarkup(html);
        for (var i = 0; i < values.Count; i++)
        {
            markup = markup.Replace($"{Open}{i}{Close}", values[i]);
        }

        return markup;
    }

    /// <summary>
    ///     vg13's chat class for a radio channel (freqtospan): its colour in the line.
    /// </summary>
    public static string RadioClass(string channel)
    {
        return channel switch
        {
            "Command" => "comradio",
            "Security" => "secradio",
            "Engineering" => "engradio",
            "Medical" => "medradio",
            "Science" => "sciradio",
            "Service" => "serradio",
            "Supply" => "supradio",
            "Syndicate" => "syndradio",
            "Binary" => "binaryradio",
            "CentCom" => "centradio",
            _ => "radio",
        };
    }
}
