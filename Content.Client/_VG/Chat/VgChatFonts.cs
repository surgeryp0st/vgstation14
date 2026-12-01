using Robust.Client.Graphics;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's fonts, loaded from the player's own system: Verdana for the body text, Georgia, Courier New,
///     Comic Sans MS and Trebuchet MS for the faces its classes use (see <see cref="VgSpanTag"/>). They are Microsoft's
///     fonts and can't be shipped with the game, but every Windows install has them. Where one is missing, callers
///     fall back to the bundled fonts.
/// </summary>
public static class VgChatFonts
{
    /// <summary>
    ///     goonchat's body text is 9pt Verdana.
    /// </summary>
    public const int VgBodySize = 9;

    private static readonly Dictionary<string, string> Families = new()
    {
        ["body"] = "Verdana",
        ["serif"] = "Georgia",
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
    ///     The size chat text is laid out at: goonchat's 9pt with Verdana, SS14's 12 without.
    /// </summary>
    public static int BodySize => HasBody ? VgBodySize : 12;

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
