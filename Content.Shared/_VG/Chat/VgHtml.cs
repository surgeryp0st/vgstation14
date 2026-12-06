using System.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Chat;

/// <summary>
///     Turns vg13's chat HTML into SS14 markup, so game text can be written (and ported) the way vg13 writes it:
///     <c>&lt;span class='warning'&gt;</c>, <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;em&gt;</c>, <c>&lt;big&gt;</c>,
///     <c>&lt;font color&gt;</c>, <c>&lt;br&gt;</c> and HTML entities. Styling goes through the client's <c>vgspan</c>
///     tag, which draws vg13's goonchat classes.
/// </summary>
/// <remarks>
///     Only for text the game writes. What players type must never go through this, as vg13 escapes their HTML: run it
///     through <see cref="Escape"/> (or SS14's own escaping) and put it inside the converted text instead.
/// </remarks>
public static class VgHtml
{
    private static readonly Regex Token = new(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*?)(/?)>", RegexOptions.Compiled);
    private static readonly Regex ClassName = new(@"^[\w-]+$", RegexOptions.Compiled);
    private static readonly Regex HexColor = new("^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})$", RegexOptions.Compiled);
    private static readonly Regex NamedColor = new("^[a-zA-Z]+$", RegexOptions.Compiled);
    private static readonly Regex Attribute = new(@"([a-zA-Z-]+)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+))", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> PassThrough = new()
    {
        ["bubbleheader"] = "BubbleHeader",
        ["bubblecontent"] = "BubbleContent",
        ["name"] = "Name",
    };

    // vg13 <font size>: HTML sizes 1-7 against the default of 3.
    private static readonly float[] FontSizes = { 0.63f, 0.82f, 1f, 1.13f, 1.5f, 2f, 3f };

    /// <summary>
    ///     vg13 HTML to SS14 markup. Unknown tags are dropped and their text kept; text is escaped for markup.
    /// </summary>
    public static string ToMarkup(string html)
    {
        var sb = new StringBuilder(html.Length + 16);
        // Which tags are open and what closes them, so a closing tag closes what its opening tag opened (or nothing).
        var open = new List<(string Tag, string? Closer)>();
        var last = 0;

        foreach (Match m in Token.Matches(html))
        {
            sb.Append(FormattedMessage.EscapeText(Decode(html[last..m.Index])));
            last = m.Index + m.Length;

            var closing = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value.ToLowerInvariant();
            var selfClosing = m.Groups[4].Value == "/";

            if (tag == "br")
            {
                sb.Append('\n');
                continue;
            }

            if (closing)
            {
                for (var i = open.Count - 1; i >= 0; i--)
                {
                    if (open[i].Tag != tag)
                        continue;

                    // Close anything left open inside it first, as browsers do.
                    for (var j = open.Count - 1; j >= i; j--)
                    {
                        sb.Append(open[j].Closer);
                    }

                    open.RemoveRange(i, open.Count - i);
                    break;
                }

                continue;
            }

            if (selfClosing)
                continue;

            // SS14's own structure tags (speech bubbles read the speaker and words from these) pass through.
            if (PassThrough.TryGetValue(tag, out var ss14Tag))
            {
                sb.Append('[').Append(ss14Tag).Append(']');
                open.Add((tag, $"[/{ss14Tag}]"));
                continue;
            }

            var style = Style(tag, m.Groups[3].Value);

            // Block elements start on a new line.
            if (tag is "p" or "div" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" && sb.Length > 0 && sb[^1] != '\n')
                sb.Append('\n');

            if (style.Length > 0)
                sb.Append("[vgspan=\"").Append(FormattedMessage.EscapeStringParameter(style)).Append("\"]");

            open.Add((tag, style.Length > 0 ? "[/vgspan]" : null));
        }

        sb.Append(FormattedMessage.EscapeText(Decode(html[last..])));

        for (var i = open.Count - 1; i >= 0; i--)
        {
            sb.Append(open[i].Closer);
        }

        return sb.ToString();
    }

    /// <summary>
    ///     A message that may still be vg13 HTML (a locale string such as <c>&lt;span class='warning'&gt;...</c>)
    ///     as SS14 markup; text that's already markup (it has <c>[</c> tags and no HTML tags) is left alone.
    /// </summary>
    public static string EnsureMarkup(string text)
    {
        return IsHtml(text) ? ToMarkup(text) : text;
    }

    private static bool IsHtml(string text)
    {
        return Token.IsMatch(text) && !text.Contains("[vgspan") && !text.Contains("[color") && !text.Contains("[bold");
    }

    /// <summary>
    ///     The popup colour for a vg13 line, from its goonchat classes: warnings and danger in red, as goonchat draws
    ///     them; notices and other coloured lines in the normal colour; plain lines <paramref name="plain"/>.
    /// </summary>
    public static Content.Shared.Popups.PopupType PopupTypeOf(string text, Content.Shared.Popups.PopupType plain)
    {
        var classes = new List<string>();
        foreach (Match m in Token.Matches(text))
        {
            if (m.Groups[1].Value == "/")
                continue;
            foreach (Match a in Attribute.Matches(m.Groups[3].Value))
            {
                if (a.Groups[1].Value.Equals("class", StringComparison.OrdinalIgnoreCase))
                    classes.AddRange((a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value).Split(' ', StringSplitOptions.RemoveEmptyEntries));
            }
        }

        // Already-converted lines carry the classes in their vgspan tags.
        foreach (Match m in VgSpanTag.Matches(text))
        {
            classes.AddRange(m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        if (classes.Any(c => c is "userdanger" or "biggerdanger"))
            return Content.Shared.Popups.PopupType.LargeCaution;
        if (classes.Any(c => c is "warning" or "danger" or "alert" or "red" or "rose" or "bad"))
            return Content.Shared.Popups.PopupType.MediumCaution;
        if (classes.Count > 0)
            return Content.Shared.Popups.PopupType.Medium;
        return plain;
    }

    private static readonly Regex VgSpanTag = new(@"\[vgspan=""([^""]*)""\]", RegexOptions.Compiled);

    /// <summary>
    ///     A game line's plain text, for popups and chat history: vg13's HTML tags and SS14's markup tags dropped,
    ///     entities decoded, &lt;br&gt; as a line break. Lines mixing both kinds are fine.
    /// </summary>
    public static string Plain(string text)
    {
        var stripped = Token.Replace(text, m => m.Groups[2].Value.Equals("br", StringComparison.OrdinalIgnoreCase) ? "\n" : "");
        return Decode(FormattedMessage.RemoveMarkupPermissive(stripped));
    }

    /// <summary>
    ///     Text (such as what a player typed) made safe to put inside vg13 HTML: tags show as typed.
    /// </summary>
    public static string Escape(string text)
    {
        return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    /// <summary>
    ///     The <c>vgspan</c> value for an HTML tag: its classes plus <c>+b</c>, <c>+i</c>, <c>#rrggbb</c> and
    ///     <c>x1.5</c> tokens. Empty for tags that change nothing.
    /// </summary>
    private static string Style(string tag, string attributes)
    {
        var tokens = new List<string>();
        string? cls = null, color = null, size = null, css = null, face = null;
        foreach (Match a in Attribute.Matches(attributes))
        {
            var value = a.Groups[2].Success ? a.Groups[2].Value : a.Groups[3].Success ? a.Groups[3].Value : a.Groups[4].Value;
            switch (a.Groups[1].Value.ToLowerInvariant())
            {
                case "class":
                    cls = value;
                    break;
                case "color":
                    color = value;
                    break;
                case "size":
                    size = value;
                    break;
                case "style":
                    css = value;
                    break;
                case "face":
                    face = value;
                    break;
            }
        }

        var heading = tag is "h1" or "h2" or "h3" or "h4" or "h5" or "h6";
        var classes = new List<string>();
        if (cls != null)
        {
            foreach (var c in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (ClassName.IsMatch(c))
                    classes.Add(c);
            }
        }

        // goonchat styles headings by element ("h1 {font-family: Georgia}", "h2.alert {color: ...}"): the client
        // knows these as the pseudo-classes "h1" and "h2.alert", which go around the plain classes so they win.
        if (heading)
            tokens.Add(tag);
        tokens.AddRange(classes);
        if (heading)
        {
            foreach (var c in classes)
            {
                tokens.Add($"{tag}.{c}");
            }
        }

        switch (tag)
        {
            case "b" or "strong":
                tokens.Add("+b");
                break;
            case "i" or "em":
                tokens.Add("+i");
                break;
            case "big":
                tokens.Add("x1.5");
                break;
            case "small":
                tokens.Add("x0.82");
                break;
            // A browser's heading sizes; the face and colour come from goonchat's h1-h6 rules.
            case "h1":
                tokens.AddRange(new[] { "+b", "x2" });
                break;
            case "h2":
                tokens.AddRange(new[] { "+b", "x1.5" });
                break;
            case "h3" or "h4" or "h5" or "h6":
                tokens.AddRange(new[] { "+b", "x1.17" });
                break;
        }

        if (face != null && Face(face) is { } f)
            tokens.Add("@" + f);

        if (color != null && ColorToken(color) is { } c2)
            tokens.Add(c2);

        if (size != null && int.TryParse(size.TrimStart('+'), out var s))
        {
            var index = size.StartsWith('+') ? 2 + s : size.StartsWith('-') ? 2 + s : s - 1;
            tokens.Add($"x{FontSizes[Math.Clamp(index, 0, FontSizes.Length - 1)].ToString(CultureInfo.InvariantCulture)}");
        }

        if (css != null)
        {
            foreach (var decl in css.Split(';'))
            {
                var parts = decl.Split(':', 2);
                if (parts.Length != 2)
                    continue;

                var value = parts[1].Trim().ToLowerInvariant();
                switch (parts[0].Trim().ToLowerInvariant())
                {
                    case "color" when ColorToken(value) is { } c3:
                        tokens.Add(c3);
                        break;
                    case "font-weight" when value is "bold" or "bolder" or "700" or "800" or "900":
                        tokens.Add("+b");
                        break;
                    case "font-family" when Face(value) is { } f2:
                        tokens.Add("@" + f2);
                        break;
                    case "font-style" when value == "italic":
                        tokens.Add("+i");
                        break;
                    case "font-size" when value.EndsWith('%') &&
                                         float.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var pct):
                        tokens.Add($"x{(pct / 100).ToString(CultureInfo.InvariantCulture)}");
                        break;
                }
            }
        }

        return string.Join(' ', tokens);
    }

    /// <summary>
    ///     The chat font face for a CSS font-family list, by its first family: <c>serif</c> (Georgia), <c>mono</c>
    ///     (Courier New), <c>comic</c> (Comic Sans), <c>rough</c> (Trebuchet MS), or null for the body font (Verdana
    ///     and other sans-serifs). Tools/_VG/chat/gen_chat_styles.py maps goonchat's classes the same way.
    /// </summary>
    public static string? Face(string fontFamily)
    {
        var first = fontFamily.Split(',')[0].Trim().Trim('\'', '"').ToLowerInvariant();
        return first switch
        {
            "georgia" or "times" or "times new roman" or "serif" => "serif",
            "courier" or "courier new" or "monospace" or "consolas" or "lucida console" => "mono",
            "comic sans" or "comic sans ms" or "cursive" => "comic",
            "trebuchet" or "trebuchet ms" => "rough",
            _ => null,
        };
    }

    private static string? ColorToken(string value)
    {
        value = value.Trim();
        if (HexColor.IsMatch(value))
            return value.ToLowerInvariant();

        // A named colour: the tag resolves it.
        return NamedColor.IsMatch(value) ? "#" + value.ToLowerInvariant() : null;
    }

    private static readonly Regex Entity = new(@"&(#x[0-9a-fA-F]+|#\d+|[a-zA-Z]+);", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Entities = new()
    {
        ["amp"] = "&", ["lt"] = "<", ["gt"] = ">", ["quot"] = "\"", ["apos"] = "'", ["nbsp"] = " ",
        ["deg"] = "°", ["middot"] = "·", ["bull"] = "•", ["hellip"] = "…", ["mdash"] = "—",
        ["ndash"] = "–", ["times"] = "×", ["copy"] = "©",
    };

    /// <summary>
    ///     HTML entities to text (by hand: the client sandbox has no HTML decoder).
    /// </summary>
    private static string Decode(string text)
    {
        if (!text.Contains('&'))
            return text;

        return Entity.Replace(text, m =>
        {
            var e = m.Groups[1].Value;
            if (e.StartsWith("#x") && int.TryParse(e[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
                return char.ConvertFromUtf32(hex);
            if (e.StartsWith('#') && int.TryParse(e[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var dec))
                return char.ConvertFromUtf32(dec);
            return Entities.TryGetValue(e.ToLowerInvariant(), out var s) ? s : m.Value;
        });
    }
}
