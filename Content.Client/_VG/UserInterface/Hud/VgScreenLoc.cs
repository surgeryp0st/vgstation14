using System.Globalization;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     A BYOND screen_loc ("EAST-1:28,SOUTH+2:7"): where a vg13 screen object sits, in tiles from the bottom left of
///     the 15x15 view, its pixel offsets as fractions of a 32 px tile.
/// </summary>
public readonly record struct VgScreenLoc(float X, float Y)
{
    /// <summary>vg13 world.view 7: the view is 15 tiles across.</summary>
    public const int View = 15;

    public static VgScreenLoc Parse(string loc)
    {
        var parts = loc.Split(',');
        return new VgScreenLoc(Axis(parts[0]), Axis(parts[1]));
    }

    private static float Axis(string text)
    {
        text = text.Trim();
        var pixels = 0f;
        var colon = text.IndexOf(':');
        if (colon >= 0)
        {
            pixels = float.Parse(text[(colon + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture);
            text = text[..colon];
        }

        // A plain number is a tile counted from 1 at the west or south edge.
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tile))
            return tile - 1 + pixels / 32f;

        var sign = text.IndexOfAny(new[] { '+', '-' });
        var name = sign < 0 ? text : text[..sign];
        var offset = sign < 0 ? 0f : float.Parse(text[sign..], NumberStyles.Float, CultureInfo.InvariantCulture);
        float origin = name switch
        {
            "WEST" or "SOUTH" => 0,
            "CENTER" => (View - 1) / 2,
            "EAST" or "NORTH" => View - 1,
            _ => throw new ArgumentException($"Unknown screen_loc anchor {name}"),
        };
        return origin + offset + pixels / 32f;
    }
}
