using Content.Client._VG.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>vg13's NanoUI look (nano/css/shared.css and layout_default.css).</summary>
public static class VgNanoStyle
{
    public static readonly Color Background = Color.FromHex("#272727");
    public static readonly Color Text = Color.White;
    public static readonly Color Label = Color.FromHex("#e9c183");
    public static readonly Color Heading = Color.FromHex("#517087");
    public static readonly Color Title = Color.FromHex("#e9c183");
    public static readonly Color Good = Color.FromHex("#4f7529");
    public static readonly Color Average = Color.FromHex("#cd6500");
    public static readonly Color Bad = Color.FromHex("#ee0000");
    public static readonly Color Highlight = Color.FromHex("#8ba5c4");
    public static readonly Color Link = Color.FromHex("#40628a");
    public static readonly Color LinkHover = Color.FromHex("#507aac");
    public static readonly Color LinkBorder = Color.FromHex("#161616");
    public static readonly Color Selected = Color.FromHex("#2f943c");
    public static readonly Color Disabled = Color.FromHex("#999999");
    public static readonly Color DisabledBorder = Color.FromHex("#666666");
    public static readonly Color Danger = Color.FromHex("#ff0000");
    public static readonly Color DangerBorder = Color.FromHex("#aa0000");
    public static readonly Color Yellow = Color.FromHex("#cacc00");
    public static readonly Color Divider = Color.FromHex("#40628a");
    public static readonly Color BarBorder = Color.FromHex("#666666");
    public static readonly Color NoticeText = Color.Black;
    public static readonly Color NoticeFallback = Color.FromHex("#d9c48f");

    /// <summary>vg13's body text is 12px Verdana.</summary>
    public const int BodyPx = 12;

    public static readonly ResPath IconRsi = new("/Textures/_VG/nano/icons16.rsi");
    public static readonly ResPath StatusRsi = new("/Textures/_VG/nano/status.rsi");
    public static readonly ResPath BackgroundTexture = new("/Textures/_VG/nano/background.png");
    public static readonly ResPath FluffTexture = new("/Textures/_VG/nano/title_fluff.png");
    public static readonly ResPath NoticeTexture = new("/Textures/_VG/nano/notice.png");

    private static readonly Dictionary<(int Px, bool Bold, bool Italic), Font> Fonts = new();

    /// <summary>
    /// Verdana from the player's system, as vg13 (and the vg chat) uses; the bundled Noto Sans where the
    /// system has none.
    /// </summary>
    public static Font Font(int px = BodyPx, bool bold = false, bool italic = false)
    {
        if (Fonts.TryGetValue((px, bold, italic), out var font))
            return font;

        var points = VgChatFonts.Points(px);
        font = VgChatFonts.Get("body", bold, italic, points) ?? Bundled(bold, italic, points);
        Fonts[(px, bold, italic)] = font;
        return font;
    }

    private static Font Bundled(bool bold, bool italic, int points)
    {
        var path = (bold, italic) switch
        {
            (true, true) => "/Fonts/NotoSans/NotoSans-BoldItalic.ttf",
            (true, false) => "/Fonts/NotoSans/NotoSans-Bold.ttf",
            (false, true) => "/Fonts/NotoSans/NotoSans-Italic.ttf",
            _ => "/Fonts/NotoSans/NotoSans-Regular.ttf",
        };
        var cache = IoCManager.Resolve<IResourceCache>();
        return new VectorFont(cache.GetResource<FontResource>(path), points);
    }

    public static Texture? Texture(ResPath path)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        return cache.TryGetResource<TextureResource>(path, out var res) ? res.Texture : null;
    }

    public static Texture? RsiState(ResPath rsi, string state)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        if (!cache.TryGetResource<RSIResource>(rsi, out var res) || !res.RSI.TryGetState(state, out var s))
            return null;
        return s.Frame0;
    }

    /// <summary>A colour attribute: vg13's class names (good, average, bad, highlight, red, ...) or a colour.</summary>
    public static Color? NamedColor(string name)
    {
        switch (name.Trim().ToLowerInvariant())
        {
            case "":
                return null;
            case "good":
            case "green":
                return Good;
            case "average":
            case "orange":
                return Average;
            case "bad":
            case "red":
                return Bad;
            case "highlight":
                return Highlight;
            case "label":
                return Label;
            case "white":
                return Color.White;
            case "blue":
                return Link;
            case "yellow":
                return Yellow;
        }
        if (Color.TryFromHex(name.Trim(), out var hex))
            return hex;
        return Color.TryFromName(name.Trim(), out var named) ? named : null;
    }
}

/// <summary>The text style a template's tags pass down to the text inside them.</summary>
public readonly record struct VgNanoTextStyle(Color Color, bool Bold, bool Italic, int Px, bool Underline = false)
{
    public static readonly VgNanoTextStyle Body = new(VgNanoStyle.Text, false, false, VgNanoStyle.BodyPx);

    public Font Font => VgNanoStyle.Font(Px, Bold, Italic);
}
