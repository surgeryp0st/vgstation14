namespace Content.Shared._VG.Cleaning;

/// <summary>
///     vg13 palette.dm BlendRYB(): mixes two colours as paints mix (red and blue make purple, not grey), through the
///     red-yellow-blue colour wheel. Used where vg13 mixes blood colours, as on bloody shoes.
/// </summary>
public static class VgRyb
{
    /// <summary>
    ///     vg13 BlendRYB(rgb1, rgb2, amount): <paramref name="amount"/> of <paramref name="a"/> and the rest
    ///     <paramref name="b"/>; the alpha is <paramref name="b"/>'s.
    /// </summary>
    public static Color Blend(Color a, Color b, float amount)
    {
        var c1 = ToRyb(a);
        var c2 = ToRyb(b);
        amount *= c1.A / 255f;

        var r = MathF.Floor(amount * c1.R + (1 - amount) * c2.R);
        var y = MathF.Floor(amount * c1.Y + (1 - amount) * c2.Y);
        var bl = MathF.Floor(amount * c1.B + (1 - amount) * c2.B);
        return ToRgb(r, y, bl, c2.A);
    }

    private static (float R, float Y, float B, float A) ToRyb(Color color)
    {
        float red = MathF.Round(color.R * 255), green = MathF.Round(color.G * 255), blue = MathF.Round(color.B * 255);
        var alpha = MathF.Round(color.A * 255);

        // Remove the white.
        var white = MathF.Min(red, MathF.Min(green, blue));
        float r = red - white, g = green - white, b = blue - white;

        var ryR = r - MathF.Min(r, g);
        var ryY = (g + MathF.Min(r, g)) / 2;
        var ryB = (b + g - MathF.Min(r, g)) / 2;

        // Normalize.
        var max = MathF.Max(r, MathF.Max(g, b));
        if (max > 0)
        {
            var n = MathF.Max(ryR, MathF.Max(ryY, ryB)) / max;
            if (n > 0.000001f)
            {
                ryR /= n;
                ryY /= n;
                ryB /= n;
            }
        }
        else
        {
            ryR = ryY = ryB = 0;
        }

        // Add the black.
        var black = MathF.Min(255 - red, MathF.Min(255 - green, 255 - blue));
        return (MathF.Floor(ryR + black), MathF.Floor(ryY + black), MathF.Floor(ryB + black), alpha);
    }

    private static Color ToRgb(float red, float yellow, float blue, float alpha)
    {
        // Remove the black.
        var black = MathF.Min(red, MathF.Min(yellow, blue));
        float r = red - black, y = yellow - black, b = blue - black;

        var rgbR = r + y - MathF.Min(y, b);
        var rgbG = y + MathF.Min(y, b);
        var rgbB = 2 * (b - MathF.Min(y, b));

        // Normalize.
        var max = MathF.Max(r, MathF.Max(y, b));
        if (max > 0)
        {
            var n = MathF.Max(rgbR, MathF.Max(rgbG, rgbB)) / max;
            if (n > 0.000001f)
            {
                rgbR /= n;
                rgbG /= n;
                rgbB /= n;
            }
        }
        else
        {
            rgbR = rgbG = rgbB = 0;
        }

        // Add the white.
        var white = MathF.Min(255 - red, MathF.Min(255 - yellow, 255 - blue));
        return new Color(
            Math.Clamp(MathF.Floor(rgbR + white), 0, 255) / 255f,
            Math.Clamp(MathF.Floor(rgbG + white), 0, 255) / 255f,
            Math.Clamp(MathF.Floor(rgbB + white), 0, 255) / 255f,
            alpha / 255f);
    }
}
