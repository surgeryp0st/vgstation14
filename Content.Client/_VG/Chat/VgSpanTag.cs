using System.Globalization;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgspan="warning +b #ff0000 x1.5"]...[/vgspan]</c>: vg13 chat styling, written by
///     <see cref="Content.Shared._VG.Chat.VgHtml"/> from vg13's HTML. The value is a list of goonchat class names
///     (coloured, bold, italic and sized as vg13's CSS has them in the current theme) and extra tokens: <c>+b</c> bold,
///     <c>+i</c> italic, <c>#rrggbb</c> or <c>#name</c> a colour, <c>x1.5</c> a size factor. Later tokens win.
/// </summary>
/// <remarks>
///     Bold and italic nest (bold inside italic is bold italic), which SS14's own [bold] and [italic] don't do: the tag
///     keeps a stack of what its open spans set.
/// </remarks>
public sealed partial class VgSpanTag : IMarkupTagHandler
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _resourceCache = default!;

    // Bold and italic of each open span, innermost last. Drawing a message pushes and pops in pairs.
    private readonly Stack<(bool Bold, bool Italic)> _open = new();

    public string Name => "vgspan";

    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        var (bold, italic) = _open.TryPeek(out var outer) ? outer : (false, false);
        Color? color = null;
        var scale = 1f;

        var classes = VgChatStyles.Classes(_cfg);
        foreach (var token in (node.Value.StringValue ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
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

            if (token[0] == '#')
            {
                if (Color.TryFromHex(token, out var hex))
                    color = hex;
                else if (Color.TryFromName(token[1..], out var named))
                    color = named;
                continue;
            }

            if (token[0] == 'x' && float.TryParse(token[1..], NumberStyles.Float, CultureInfo.InvariantCulture, out var factor))
            {
                scale *= factor;
                continue;
            }

            if (!classes.TryGetValue(token, out var style))
                continue;

            color = style.Color ?? color;
            bold |= style.Bold;
            italic |= style.Italic;
            scale *= style.Scale;
        }

        _open.Push((bold, italic));
        context.Color.Push(color ?? (context.Color.TryPeek(out var current) ? current : VgChatStyles.Text(_cfg)));

        var fontId = bold && italic ? "DefaultBoldItalic" : bold ? "DefaultBold" : italic ? "DefaultItalic" : FontTag.DefaultFont;
        var size = (int) MathF.Round(FontTag.GetSizeForFontTag(context.Font, node) * scale);
        var sized = new MarkupNode(Name, null, new Dictionary<string, MarkupParameter> { ["size"] = new(Math.Max(size, 6)) });
#pragma warning disable CS0618 // The same font lookup SS14's own tags use.
        context.Font.Push(FontTag.CreateFont(context.Font, sized, _resourceCache, _prototype, fontId));
#pragma warning restore CS0618
    }

    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        _open.TryPop(out _);
        context.Color.Pop();
        context.Font.Pop();
    }
}
