using Content.Client._VG.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Utility;

namespace Content.Client._VG.VGUI;

/// <summary>Fonts and art shared by every VGUI theme; the colours are each theme's <see cref="VgUiPalette"/>.</summary>
public static class VgUiStyle
{
    /// <summary>vg13's body text is 12px Verdana.</summary>
    public const int BodyPx = 12;

    public static readonly ResPath IconRsi = new("/Textures/_VG/nano/icons16.rsi");
    public static readonly ResPath StatusRsi = new("/Textures/_VG/nano/status.rsi");
    public static readonly ResPath BackgroundTexture = new("/Textures/_VG/nano/background.png");
    public static readonly ResPath FluffTexture = new("/Textures/_VG/nano/title_fluff.png");
    public static readonly ResPath NoticeTexture = new("/Textures/_VG/nano/notice.png");

    private static readonly Dictionary<(int Px, bool Bold, bool Italic, bool Mono), Font> Fonts = new();

    /// <summary>
    /// Verdana from the player's system, as vg13 (and the vg chat) uses; the bundled Noto Sans where the
    /// system has none.
    /// </summary>
    public static Font Font(int px = BodyPx, bool bold = false, bool italic = false, bool mono = false)
    {
        if (Fonts.TryGetValue((px, bold, italic, mono), out var font))
            return font;

        var points = VgChatFonts.Points(px);
        font = mono
            ? VgChatFonts.Get("mono", bold, italic, points) ?? BundledMono(bold, italic, points)
            : VgChatFonts.Get("body", bold, italic, points) ?? Bundled(bold, italic, points);
        Fonts[(px, bold, italic, mono)] = font;
        return font;
    }

    /// <summary>Courier New where the system has it, as BYOND's &lt;tt&gt;; the bundled Roboto Mono otherwise.</summary>
    private static Font BundledMono(bool bold, bool italic, int points)
    {
        var path = bold ? "/Fonts/RobotoMono/RobotoMono-Bold.ttf"
            : italic ? "/Fonts/RobotoMono/RobotoMono-Italic.ttf"
            : "/Fonts/RobotoMono/RobotoMono-Regular.ttf";
        var cache = IoCManager.Resolve<IResourceCache>();
        return new VectorFont(cache.GetResource<FontResource>(path), points);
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
}

/// <summary>The text style a template's tags pass down to the text inside them.</summary>
public readonly record struct VgUiTextStyle(Color Color, bool Bold, bool Italic, int Px, bool Underline = false, bool Mono = false)
{
    public Font Font => VgUiStyle.Font(Px, Bold, Italic, Mono);
}
