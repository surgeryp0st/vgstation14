using System.Linq;

namespace Content.Shared._VG.Painting;

/// <summary>
///     vg13's custom paintings: /datum/custom_painting (custom_painting_datum.dm) and the browser paint tool
///     (paintTool.js), whose colour maths the client's painting window and the server's bucket fills share.
/// </summary>
public static class VgCanvas
{
    /// <summary>vg13 PENCIL_STRENGTH_MAX: pens, crayons and hair dye only shade.</summary>
    public const float PencilStrength = 0.15f;

    /// <summary>vg13 MAX_NAME_LEN and MAX_MESSAGE_LEN, for the plaque.</summary>
    public const int MaxName = 26;
    public const int MaxDescription = 1024;

    public static readonly Color NanoNone = Color.FromHex("#161616");
    public static readonly Color NanoLimited = Color.FromHex("#999999");

    /// <summary>White nano paint is stored a shade off white: BYOND wouldn't make pure white glow.</summary>
    public static readonly Color NanoWhite = Color.FromHex("#FEFEFE");

    /// <summary>vg13 blank_contents(): all the canvas's own colour, nothing glowing.</summary>
    public static void Blank(VgCanvasComponent canvas)
    {
        canvas.Components.Clear();
        BucketFill(canvas, canvas.BaseColor, VgPaintLight.None);
    }

    /// <summary>vg13 bucket_fill(): the whole canvas one colour.</summary>
    public static void BucketFill(VgCanvasComponent canvas, Color color, VgPaintLight light)
    {
        var size = canvas.Width * canvas.Height;
        canvas.Bitmap = Enumerable.Repeat(color, size).ToList();
        var glow = light == VgPaintLight.None ? Color.Black : SameRgb(color, Color.White) ? NanoWhite : color;
        canvas.Nanomap = Enumerable.Repeat(glow, size).ToList();
    }

    /// <summary>vg13 is_blank(): nothing painted and no plaque.</summary>
    public static bool IsBlank(VgCanvasComponent canvas)
    {
        if (canvas.Author != string.Empty || canvas.Title != string.Empty || canvas.Description != string.Empty)
            return false;

        return canvas.Bitmap.All(c => SameRgba(c, canvas.BaseColor)) && canvas.Nanomap.All(c => SameRgb(c, Color.Black));
    }

    public static bool Glows(VgCanvasComponent canvas)
    {
        return canvas.Nanomap.Any(c => !SameRgb(c, Color.Black));
    }

    /// <summary>
    ///     vg13 smear(): <paramref name="amount"/> random pixels each run <paramref name="strength"/> rows down, the
    ///     bottom ones wrapping to the top as clean canvas.
    /// </summary>
    public static void Smear(VgCanvasComponent canvas, int amount, int strength, System.Random random)
    {
        var count = canvas.Bitmap.Count;
        if (count == 0)
            return;

        var indices = Enumerable.Range(0, count).ToList();
        var shifted = new List<(int Index, Color Color, Color Glow)>();
        for (var i = 0; i < amount && indices.Count > 0; i++)
        {
            var pick = random.Next(indices.Count);
            var index = indices[pick];
            indices.RemoveAt(pick);
            shifted.Add((index, canvas.Bitmap[index], canvas.Nanomap[index]));
        }

        foreach (var (index, color, glow) in shifted)
        {
            var (c, g) = (color, glow);
            for (var i = 0; i < strength; i++)
            {
                var target = index + canvas.Width;
                if (target >= count)
                {
                    target -= count;
                    (c, g) = (canvas.BaseColor, Color.Black);
                }

                canvas.Bitmap[target] = c;
                canvas.Nanomap[target] = g;
            }
        }
    }

    /// <summary>vg13 get_components(): "an acrylic painting", "a crayon drawing", "a pen ink and crayon drawing".</summary>
    public static string Materials(IReadOnlyList<string> components)
    {
        if (components.Count == 0)
            return string.Empty;

        var drawing = components.All(c => c is "crayon" or "pen ink");
        var first = components[0];
        var text = (first.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(first[0])) ? "an " : "a ") + first;
        for (var i = 1; i < components.Count; i++)
        {
            text += (i == components.Count - 1 ? " and " : ", ") + components[i];
        }

        return text + (drawing ? " drawing" : " painting");
    }

    #region paintTool.js

    /// <summary>
    ///     paintTool.js pixelDraw(): paint <paramref name="paint"/> at strength <paramref name="alpha"/> onto a pixel,
    ///     blending as paints do; nano paint adds its light, anything else covers up what glowed.
    /// </summary>
    public static void PixelDraw(List<Color> bitmap, List<Color> nanomap, int index, Color paint, float alpha, VgPaintLight light)
    {
        var original = bitmap[index];
        bitmap[index] = light == VgPaintLight.Full ? Additive(paint, original, alpha) : RybBlend(paint, original, alpha);

        if (light != VgPaintLight.None)
            nanomap[index] = SameRgb(paint, Color.White) ? NanoWhite : Additive(paint, nanomap[index], alpha);
        else
            nanomap[index] = RybBlend(Color.Black, nanomap[index], alpha);
    }

    /// <summary>
    ///     paintTool.js lineDraw(): the pixels between two points, neither included, for a mouse that moved more than a
    ///     pixel at once.
    /// </summary>
    public static IEnumerable<(int X, int Y)> Line(int x1, int y1, int x2, int y2)
    {
        var sx = x2 - x1;
        var sy = y2 - y1;
        float dx, dy;
        int steps;
        if (Math.Abs(sx) > Math.Abs(sy))
        {
            steps = Math.Abs(sx);
            dx = Math.Sign(sx);
            dy = sy / (float) Math.Abs(sx);
        }
        else if (sy != 0)
        {
            steps = Math.Abs(sy);
            dx = sx / (float) Math.Abs(sy);
            dy = Math.Sign(sy);
        }
        else
        {
            yield break;
        }

        for (var i = 1; i < steps; i++)
        {
            yield return (x1 + JsRound(i * dx), y1 + JsRound(i * dy));
        }
    }

    /// <summary>paintTool.js colorAdditiveBlend(): each channel of the paint brighter than the canvas moves toward it.</summary>
    public static Color Additive(Color paint, Color canvas, float alpha)
    {
        static float Channel(float c1, float c2, float alpha)
        {
            var a = MathF.Round(c1 * 255);
            var b = MathF.Round(c2 * 255);
            return (b >= a ? b : JsRound(b + (a - b) * alpha)) / 255f;
        }

        return new Color(Channel(paint.R, canvas.R, alpha), Channel(paint.G, canvas.G, alpha),
            Channel(paint.B, canvas.B, alpha), Channel(paint.A, canvas.A, alpha));
    }

    /// <summary>paintTool.js colorRybBlend(): mixing in the red-yellow-blue colour wheel, as paint mixes.</summary>
    public static Color RybBlend(Color paint, Color canvas, float alpha)
    {
        var c1 = ToRyb(paint);
        var c2 = ToRyb(canvas);
        var a = MathF.Min(255f, c1.A * alpha + c2.A);
        alpha *= c1.A / 255f;
        return ToRgb(JsRound(alpha * c1.R + (1 - alpha) * c2.R), JsRound(alpha * c1.Y + (1 - alpha) * c2.Y),
            JsRound(alpha * c1.B + (1 - alpha) * c2.B), a);
    }

    private static (float R, float Y, float B, float A) ToRyb(Color color)
    {
        float red = MathF.Round(color.R * 255), green = MathF.Round(color.G * 255), blue = MathF.Round(color.B * 255);
        var white = MathF.Min(red, MathF.Min(green, blue));
        float r = red - white, g = green - white, b = blue - white;

        var ryR = r - MathF.Min(r, g);
        var ryY = (g + MathF.Min(r, g)) / 2;
        var ryB = (b + g - MathF.Min(r, g)) / 2;

        var max = MathF.Max(r, MathF.Max(g, b));
        var n = max > 0 ? MathF.Max(ryR, MathF.Max(ryY, ryB)) / max : float.NaN;
        if (n > 0.000001f)
        {
            ryR /= n;
            ryY /= n;
            ryB /= n;
        }

        var black = MathF.Min(255 - red, MathF.Min(255 - green, 255 - blue));
        return (JsRound(ryR + black), JsRound(ryY + black), JsRound(ryB + black), MathF.Round(color.A * 255));
    }

    private static Color ToRgb(float red, float yellow, float blue, float alpha)
    {
        var black = MathF.Min(red, MathF.Min(yellow, blue));
        float r = red - black, y = yellow - black, b = blue - black;

        var rgbR = r + y - MathF.Min(y, b);
        var rgbG = y + MathF.Min(y, b);
        var rgbB = 2 * (b - MathF.Min(y, b));

        var max = MathF.Max(r, MathF.Max(y, b));
        var n = max > 0 ? MathF.Max(rgbR, MathF.Max(rgbG, rgbB)) / max : float.NaN;
        if (n > 0.000001f)
        {
            rgbR /= n;
            rgbG /= n;
            rgbB /= n;
        }

        var white = MathF.Min(255 - red, MathF.Min(255 - yellow, 255 - blue));
        return new Color(
            Math.Clamp(JsRound(rgbR + white), 0, 255) / 255f,
            Math.Clamp(JsRound(rgbG + white), 0, 255) / 255f,
            Math.Clamp(JsRound(rgbB + white), 0, 255) / 255f,
            Math.Clamp(alpha, 0, 255) / 255f);
    }

    /// <summary>JavaScript's Math.round: halves round up.</summary>
    private static int JsRound(float x) => (int) MathF.Floor(x + 0.5f);

    #endregion

    public static bool SameRgb(Color a, Color b) => a.ToHexNoAlpha() == b.ToHexNoAlpha();

    public static bool SameRgba(Color a, Color b) => a.ToHex() == b.ToHex();
}
