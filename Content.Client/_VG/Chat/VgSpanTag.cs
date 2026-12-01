using System.Globalization;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgspan="warning +b #ff0000 x1.5 @serif"]...[/vgspan]</c>: vg13 chat styling, written by
///     <see cref="Content.Shared._VG.Chat.VgHtml"/> from vg13's HTML. The value is a list of goonchat class names
///     (coloured, bold, italic, sized and in the font face vg13's CSS gives them in the current theme) and extra
///     tokens: <c>+b</c> bold, <c>+i</c> italic, <c>#rrggbb</c> or <c>#name</c> a colour, <c>x1.5</c> a size factor,
///     <c>@face</c> a font face. Later tokens win.
/// </summary>
/// <remarks>
///     <para>
///     Bold, italic and the face nest (bold inside italic is bold italic), which SS14's own [bold] and [italic] don't
///     do: the tag keeps a stack of what its open spans set.
///     </para>
///     <para>
///     A face is a set of font prototypes: <c>VgChatComic</c>, <c>VgChatComicBold</c>, <c>VgChatComicItalic</c> and
///     <c>VgChatComicBoldItalic</c> for <c>@comic</c>. Missing styles fall back to the face's bold or regular font,
///     and a face with no fonts at all to the normal chat font, so adding a face is only a matter of adding fonts.
///     </para>
/// </remarks>
public sealed partial class VgSpanTag : IMarkupTagHandler
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _resourceCache = default!;

    // The style each font this tag pushes stands for, so a nested span reads the outer span's style off the font on
    // top of the context's stack. (A stack of our own would be left with open spans when the engine stops laying out
    // a line early, and leak their style into later text.) Fonts are cached, so this stays small.
    private readonly Dictionary<Font, (bool Bold, bool Italic, string? Face)> _styleOf = new();
    private readonly Dictionary<(string Id, int Size), Font> _bundled = new();

    public string Name => "vgspan";

    /// <summary>
    ///     What a vgspan value sets. Null fields leave what's around the span.
    /// </summary>
    public readonly record struct Parsed(Color? Color, bool? Bold, bool? Italic, float Scale, string? Face);

    public static Parsed Parse(string value, Dictionary<string, VgChatStyle> classes)
    {
        Color? color = null;
        bool? bold = null, italic = null;
        string? face = null;
        var scale = 1f;

        foreach (var token in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (token)
            {
                case "+b":
                    bold = true;
                    continue;
                case "+i":
                    italic = true;
                    continue;
            }

            switch (token[0])
            {
                case '#':
                    if (Color.TryFromHex(token, out var hex))
                        color = hex;
                    else if (Color.TryFromName(token[1..], out var named))
                        color = named;
                    continue;
                case '@':
                    face = token.Length > 1 ? token[1..] : null;
                    continue;
                case 'x' when float.TryParse(token[1..], NumberStyles.Float, CultureInfo.InvariantCulture, out var factor):
                    scale *= factor;
                    continue;
            }

            if (!classes.TryGetValue(token, out var style))
                continue;

            color = style.Color ?? color;
            if (style.Bold)
                bold = true;
            if (style.Italic)
                italic = true;
            face = style.Face ?? face;
            scale *= style.Scale;
        }

        return new Parsed(color, bold, italic, scale, face);
    }

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        var (bold, italic, face) = context.Font.TryPeek(out var outerFont) && _styleOf.TryGetValue(outerFont, out var outer)
            ? outer
            : (false, false, null);
        var parsed = Parse(node.Value.StringValue ?? "", VgChatStyles.Classes(_cfg));
        bold |= parsed.Bold ?? false;
        italic |= parsed.Italic ?? false;
        face = parsed.Face ?? face;

        context.Color.Push(parsed.Color ?? (context.Color.TryPeek(out var current) ? current : VgChatStyles.Text(_cfg)));

        // Tiny sizes are allowed: VgChatLayout uses them for spacer lines.
        var size = Math.Max((int) MathF.Round(FontTag.GetSizeForFontTag(context.Font, node) * parsed.Scale), 1);

        // goonchat's own font from the player's system (Verdana, Comic Sans, ...), else the bundled ones.
        var font = VgChatFonts.Get(face ?? "body", bold, italic, size) ?? Bundled(FontId(face, bold, italic), size, context);
        _styleOf[font] = (bold, italic, face);
        context.Font.Push(font);
    }

    private Font Bundled(string fontId, int size, MarkupDrawingContext context)
    {
        if (_bundled.TryGetValue((fontId, size), out var font))
            return font;

        var sized = new MarkupNode(Name, null, new Dictionary<string, MarkupParameter> { ["size"] = new(size) });
#pragma warning disable CS0618 // The same font lookup SS14's own tags use.
        font = FontTag.CreateFont(context.Font, sized, _resourceCache, _prototype, fontId);
#pragma warning restore CS0618
        _bundled[(fontId, size)] = font;
        return font;
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Color.Pop();
        context.Font.Pop();
    }

    private string FontId(string? face, bool bold, bool italic)
    {
        var style = bold && italic ? "BoldItalic" : bold ? "Bold" : italic ? "Italic" : "";
        if (face != null)
        {
            // Strings only: char + string compiles to a span constructor the client sandbox refuses.
            var prefix = string.Concat("VgChat", face.Substring(0, 1).ToUpperInvariant(), face.Substring(1));
            if (_prototype.HasIndex<FontPrototype>(prefix + style))
                return prefix + style;
            if (bold && _prototype.HasIndex<FontPrototype>(prefix + "Bold"))
                return prefix + "Bold";
            if (_prototype.HasIndex<FontPrototype>(prefix))
                return prefix;
        }

        return style == "" ? FontTag.DefaultFont : "Default" + style;
    }
}
