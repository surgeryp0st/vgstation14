using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._VG.Chat;

/// <summary>
///     The chat log's font: goonchat's Verdana (<see cref="VgChatFonts"/>, or the bundled font without it) at each size
///     <c>vg.chat_font_size</c> allows, one style class per size, which <see cref="VgChatTheme"/> puts on the log.
/// </summary>
[CommonSheetlet]
public sealed class VgChatSheetlet : Sheetlet<PalettedStylesheet>
{
    public const int MinSize = 10;
    public const int MaxSize = 24;

    public static string StyleClass(int pixels)
    {
        return "VgChatLog" + Math.Clamp(pixels, MinSize, MaxSize);
    }

    public static IEnumerable<int> Sizes()
    {
        for (var size = MinSize; size <= MaxSize; size++)
        {
            yield return size;
        }
    }

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        var rules = new List<StyleRule>();
        foreach (var pixels in Sizes())
        {
            var points = VgChatFonts.Points(pixels);
            var font = VgChatFonts.Get("body", false, false, points) ??
                       new VectorFont(cache.GetResource<FontResource>(VgChatFonts.FallbackFont), points);
            rules.Add(E<OutputPanel>().Class(StyleClass(pixels)).Font(font));
        }

        return rules.ToArray();
    }
}
