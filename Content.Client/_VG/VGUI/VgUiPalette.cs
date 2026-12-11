using Content.Shared._VG.VGUI;
using Robust.Client.UserInterface;

namespace Content.Client._VG.VGUI;

/// <summary>
/// A VGUI theme's colours and window chrome, each from the vg13 UI it copies: <see cref="Nano"/>
/// (nano/css/shared.css, layout_default.css), <see cref="Browser"/> (html/browser/common.css, the
/// /datum/browser page) and <see cref="Tgui"/> (tgui's default theme).
/// </summary>
public sealed class VgUiPalette
{
    public VgUiTheme Theme { get; init; }

    public Color Background { get; init; } = Color.FromHex("#272727");
    public Color Text { get; init; } = Color.White;
    public Color Label { get; init; } = Color.FromHex("#e9c183");
    public Color Heading { get; init; } = Color.FromHex("#517087");
    public Color Good { get; init; } = Color.FromHex("#4f7529");
    public Color Average { get; init; } = Color.FromHex("#cd6500");
    public Color Bad { get; init; } = Color.FromHex("#ee0000");
    public Color Highlight { get; init; } = Color.FromHex("#8ba5c4");
    public Color Link { get; init; } = Color.FromHex("#40628a");
    public Color LinkHover { get; init; } = Color.FromHex("#507aac");
    public Color LinkBorder { get; init; } = Color.FromHex("#161616");
    public Color Selected { get; init; } = Color.FromHex("#2f943c");
    public Color Disabled { get; init; } = Color.FromHex("#999999");
    public Color DisabledBorder { get; init; } = Color.FromHex("#666666");
    public Color Danger { get; init; } = Color.FromHex("#ff0000");
    public Color DangerBorder { get; init; } = Color.FromHex("#aa0000");
    public Color Yellow { get; init; } = Color.FromHex("#cacc00");
    public Color Divider { get; init; } = Color.FromHex("#40628a");
    public Color BarBorder { get; init; } = Color.FromHex("#666666");
    public Color BarBackground { get; init; } = Color.Black;
    public Color PanelBackground { get; init; } = Color.Black;
    public Color PanelBorder { get; init; } = Color.FromHex("#40628a");
    public Color InputBackground { get; init; } = Color.FromHex("#1a1a1a");

    /// <summary>The notice box: vg13 Nano tiles notice.png over this colour; the browser page has the colour only.</summary>
    public Color NoticeBackground { get; init; } = Color.FromHex("#d9c48f");
    public Color NoticeText { get; init; } = Color.Black;
    public bool NoticeTexture { get; init; } = true;
    public bool NoticeBold { get; init; } = true;
    public int NoticePx { get; init; } = VgUiStyle.BodyPx;

    /// <summary>good/average/bad text is bold (Nano's shared.css); the browser page and tgui only colour it.</summary>
    public bool StatusBold { get; init; } = true;

    /// <summary>Headings carry a line under them (tgui's section titles).</summary>
    public bool HeadingRule { get; init; }

    /// <summary>The title bar: its colour (transparent over Nano's background art), text and font.</summary>
    public Color TitleBar { get; init; } = Color.Transparent;
    public Color TitleBarBorder { get; init; } = Color.Transparent;
    public Color Title { get; init; } = Color.FromHex("#e9c183");
    public int TitlePx { get; init; } = 16;
    public bool TitleMono { get; init; }
    public float TitleHeight { get; init; } = 30;

    public static readonly VgUiPalette Nano = new() { Theme = VgUiTheme.Nano };

    public static readonly VgUiPalette Browser = new()
    {
        Theme = VgUiTheme.Browser,
        StatusBold = false,
        Label = Color.FromHex("#98b0c3"),
        Good = Color.FromHex("#00ff00"),
        Average = Color.FromHex("#d09000"),
        Bad = Color.FromHex("#ff0000"),
        Danger = Color.FromHex("#472121"),
        DangerBorder = Color.FromHex("#161616"),
        LinkHover = Color.White,
        NoticeBackground = Color.FromHex("#e9c183"),
        NoticeText = Color.FromHex("#15345a"),
        NoticeTexture = false,
        NoticeBold = false,
        NoticePx = 10,
        TitleBar = Color.FromHex("#383838"),
        TitleBarBorder = Color.FromHex("#161616"),
        Title = Color.FromHex("#98b0c3"),
        TitleMono = true,
        TitleHeight = 32,
    };

    public static readonly VgUiPalette Tgui = new()
    {
        Theme = VgUiTheme.Tgui,
        StatusBold = false,
        Background = Color.FromHex("#252525"),
        Label = Color.FromHex("#7e90a7"),
        Heading = Color.White,
        HeadingRule = true,
        Good = Color.FromHex("#5baa27"),
        Average = Color.FromHex("#f08f11"),
        Bad = Color.FromHex("#db2828"),
        Link = Color.FromHex("#4972a1"),
        LinkHover = Color.FromHex("#5a87bb"),
        LinkBorder = Color.Transparent,
        Selected = Color.FromHex("#1b9638"),
        Disabled = Color.FromHex("#4c4c4c"),
        DisabledBorder = Color.Transparent,
        Danger = Color.FromHex("#db2828"),
        DangerBorder = Color.Transparent,
        Divider = Color.FromHex("#4972a1"),
        BarBorder = Color.FromHex("#4972a1"),
        BarBackground = Color.Transparent,
        PanelBackground = Color.FromHex("#1a1a1a"),
        PanelBorder = Color.Transparent,
        InputBackground = Color.FromHex("#0a0a0a"),
        NoticeBackground = Color.FromHex("#bb9b68"),
        NoticeText = Color.Black,
        NoticeTexture = false,
        NoticeBold = false,
        TitleBar = Color.FromHex("#363636"),
        TitleBarBorder = Color.FromHex("#161616"),
        Title = Color.White.WithAlpha(0.75f),
        TitlePx = 14,
        TitleHeight = 32,
    };

    public static VgUiPalette For(VgUiTheme theme)
    {
        return theme switch
        {
            VgUiTheme.Browser => Browser,
            VgUiTheme.Tgui => Tgui,
            _ => Nano,
        };
    }

    /// <summary>The palette of the window a control is in (Nano outside one).</summary>
    public static VgUiPalette Of(Control control)
    {
        for (var c = control.Parent; c != null; c = c.Parent)
        {
            if (c is VgUiView view)
                return view.Palette;
        }
        return Nano;
    }

    public VgUiTextStyle Body => new(Text, false, false, VgUiStyle.BodyPx);

    /// <summary>A colour attribute: vg13's class names (good, average, bad, highlight, red, ...) or a colour.</summary>
    public Color? NamedColor(string name)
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
