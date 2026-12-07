using Content.Client._VG.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._VG.NanoUI;

/// <summary>vg13's NanoUI look (nano/css/shared.css and layout_default.css).</summary>
public static class VgNanoStyle
{
    /// <summary>The theme of the window being drawn up; <see cref="VgNanoView.Render"/> sets it for the time it renders.</summary>
    public static VgNanoTheme Current = VgNanoTheme.Default;

    public static Color Background => Current.Background;
    public static Color Text => Current.Text;
    public static Color Label => Current.Label;
    public static Color Heading => Current.Heading;
    public static Color Title => Current.Title;
    public static Color Highlight => Current.Highlight;
    public static Color Link => Current.Link;
    public static Color LinkHover => Current.LinkHover;
    public static Color LinkBorder => Current.LinkBorder;
    public static Color Selected => Current.Selected;
    public static Color Disabled => Current.Disabled;
    public static Color DisabledBorder => Current.DisabledBorder;
    public static Color Divider => Current.Divider;

    public static readonly Color Good = Color.FromHex("#4f7529");
    public static readonly Color Average = Color.FromHex("#cd6500");
    public static readonly Color Bad = Color.FromHex("#ee0000");
    public static readonly Color Danger = Color.FromHex("#ff0000");
    public static readonly Color DangerBorder = Color.FromHex("#aa0000");
    public static readonly Color Yellow = Color.FromHex("#cacc00");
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

    private static readonly Dictionary<(string Face, int Px, bool Bold, bool Italic), Font> Fonts = new();

    /// <summary>
    /// Verdana from the player's system, as vg13 (and the vg chat) uses; the bundled Noto Sans where the
    /// system has none.
    /// </summary>
    public static Font Font(int px = 0, bool bold = false, bool italic = false, VgNanoTheme? theme = null)
    {
        theme ??= Current;
        if (px <= 0)
            px = theme.BodyPx;
        if (Fonts.TryGetValue((theme.Face, px, bold, italic), out var font))
            return font;

        var points = VgChatFonts.Points(px);
        font = VgChatFonts.Get(theme.Face, bold, italic, points) ?? VgChatFonts.Get("body", bold, italic, points) ?? Bundled(bold, italic, points);
        Fonts[(theme.Face, px, bold, italic)] = font;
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
    /// <summary>The current theme's body text.</summary>
    public static VgNanoTextStyle Body => new(VgNanoStyle.Text, false, false, VgNanoStyle.Current.BodyPx);

    public Font Font => VgNanoStyle.Font(Px, Bold, Italic);
}

/// <summary>
/// How a NanoUI window looks. vg13's NanoUI windows share one look (<see cref="Default"/>); its PDA is a plain
/// browser page with its own stylesheet (<see cref="Pda"/>). A window's data picks one with a <c>theme</c> value.
/// </summary>
public sealed class VgNanoTheme
{
    public Color Background = Color.FromHex("#272727");
    public Color Text = Color.White;
    public Color Label = Color.FromHex("#e9c183");
    public Color Heading = Color.FromHex("#517087");
    public Color Title = Color.FromHex("#e9c183");
    public Color Highlight = Color.FromHex("#8ba5c4");
    public Color Link = Color.FromHex("#40628a");
    public Color LinkHover = Color.FromHex("#507aac");
    public Color LinkBorder = Color.FromHex("#161616");
    public Color Selected = Color.FromHex("#2f943c");
    public Color Disabled = Color.FromHex("#999999");
    public Color DisabledBorder = Color.FromHex("#666666");
    public Color Divider = Color.FromHex("#40628a");

    /// <summary>The text box's fill.</summary>
    public Color Input = Color.FromHex("#1a1a1a");

    /// <summary>The title bar's fill; null leaves the window's background showing.</summary>
    public Color? TitleBar;

    /// <summary>uiBackground.png along the top of the window.</summary>
    public bool BackgroundArt = true;

    /// <summary>Buttons are a browser's links: underlined text, no box.</summary>
    public bool FlatLinks;

    /// <summary>The body text's size in vg13's pixels, and its face (one of VgChatFonts').</summary>
    public int BodyPx = VgNanoStyle.BodyPx;
    public string Face = "body";

    public static readonly VgNanoTheme Default = new();

    /// <summary>
    /// vg13 html/browser/PDA.css on a bare browser page: olive, black text and black links, the browser's own
    /// serif at its 16 pixels.
    /// </summary>
    public static readonly VgNanoTheme Pda = new()
    {
        Background = Color.FromHex("#808000"),
        Text = Color.Black,
        Label = Color.Black,
        Heading = Color.Black,
        Title = Color.Black,
        Highlight = Color.FromHex("#2a2a00"),
        Link = Color.Black,
        LinkHover = Color.FromHex("#a0a030"),
        LinkBorder = Color.FromHex("#4d4d00"),
        Selected = Color.FromHex("#b4b450"),
        Disabled = Color.FromHex("#55551c"),
        DisabledBorder = Color.FromHex("#55551c"),
        Divider = Color.FromHex("#4d4d00"),
        Input = Color.White,
        TitleBar = Color.FromHex("#6b6b00"),
        BackgroundArt = false,
        FlatLinks = true,
        BodyPx = 16,
        Face = "times",
    };

    public static VgNanoTheme Get(string? name) => name == "pda" ? Pda : Default;
}
