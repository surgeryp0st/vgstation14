using Content.Shared._VG.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's fonts, loaded from the player's own system: Verdana for the body text, Georgia, Courier New,
///     Comic Sans MS and Trebuchet MS for the faces its classes use (see <see cref="VgSpanTag"/>). They are Microsoft's
///     fonts and can't be shipped with the game, but every Windows install has them. Where one is missing, callers
///     fall back to the bundled fonts.
/// </summary>
public static class VgChatFonts
{
    public const string FallbackFont = "/Fonts/NotoSans/NotoSans-Regular.ttf";

    private static readonly Dictionary<string, string> Families = new()
    {
        ["body"] = "Verdana",
        ["serif"] = "Georgia",
        ["times"] = "Times New Roman",
        ["mono"] = "Courier New",
        ["comic"] = "Comic Sans MS",
        ["rough"] = "Trebuchet MS",
    };

    private static readonly Dictionary<(string Face, bool Bold, bool Italic), ISystemFontFace?> Faces = new();
    private static readonly Dictionary<(string Face, bool Bold, bool Italic, int Size), Font> Loaded = new();

    /// <summary>
    ///     True if the player's system has goonchat's body font, so the chat is drawn in it.
    /// </summary>
    public static bool HasBody => Find("body", false, false) != null;

    /// <summary>
    ///     The chat text's size in pixels (<see cref="VgCCVars.ChatFontSize"/>, goonchat's 14px by default).
    /// </summary>
    public static int PixelSize(IConfigurationManager cfg)
    {
        return Math.Clamp(cfg.GetCVar(VgCCVars.ChatFontSize), VgChatSheetlet.MinSize, VgChatSheetlet.MaxSize);
    }

    /// <summary>
    ///     Font sizes are points at 96 DPI: 14px is 10.5pt, rounded up.
    /// </summary>
    public static int Points(int pixels)
    {
        return (int) MathF.Round(pixels * 0.75f, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    ///     The chat text's font size in points.
    /// </summary>
    public static int BodySize => Points(PixelSize(IoCManager.Resolve<IConfigurationManager>()));

    /// <summary>
    ///     The chat text's font at its current size, for controls drawn inside chat lines (name links, Examine links,
    ///     the repeat badge). The engine doesn't count a control's height in a line's, so a control in a bigger font
    ///     overlaps the next line.
    /// </summary>
    public static Font? LineFont(bool bold = false)
    {
        return Get("body", bold, false, BodySize) ?? Bundled(bold, BodySize);
    }

    /// <summary>
    ///     The height of one line of chat text, in UI units.
    /// </summary>
    public static float LineHeight()
    {
        return LineFont() is { } font ? font.GetLineHeight(1f) : 16f;
    }

    private static readonly Dictionary<(bool Bold, int Size), Font> BundledFonts = new();

    private static Font? Bundled(bool bold, int size)
    {
        if (BundledFonts.TryGetValue((bold, size), out var font))
            return font;

        var cache = IoCManager.Resolve<Robust.Client.ResourceManagement.IResourceCache>();
        var path = bold ? "/Fonts/NotoSans/NotoSans-Bold.ttf" : FallbackFont;
        font = new VectorFont(cache.GetResource<Robust.Client.ResourceManagement.FontResource>(path), size);
        BundledFonts[(bold, size)] = font;
        return font;
    }

    /// <summary>
    ///     A face's system font in this style and size, or null if the system doesn't have it.
    /// </summary>
    public static Font? Get(string face, bool bold, bool italic, int size)
    {
        if (Loaded.TryGetValue((face, bold, italic, size), out var font))
            return font;

        if (Find(face, bold, italic) is not { } systemFace)
            return null;

        font = systemFace.Load(size);
        Loaded[(face, bold, italic, size)] = font;
        return font;
    }

    private static ISystemFontFace? Find(string face, bool bold, bool italic)
    {
        if (Faces.TryGetValue((face, bold, italic), out var found))
            return found;

        found = null;
        var manager = IoCManager.Resolve<ISystemFontManager>();
        if (Families.TryGetValue(face, out var family) && manager.IsSupported)
        {
            // The closest style of the family: weight and slant both right beats either.
            var best = -1;
            foreach (var candidate in manager.SystemFontFaces)
            {
                if (!string.Equals(candidate.FamilyName, family, StringComparison.OrdinalIgnoreCase))
                    continue;

                var score = 0;
                if ((candidate.Weight >= FontWeight.SemiBold) == bold)
                    score += 2;
                if ((candidate.Slant != FontSlant.Normal) == italic)
                    score += 1;
                if (candidate.Width == FontWidth.Normal)
                    score += 4;

                if (score <= best)
                    continue;

                best = score;
                found = candidate;
            }
        }

        Faces[(face, bold, italic)] = found;
        return found;
    }
}
