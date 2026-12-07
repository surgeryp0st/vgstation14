// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Diagnostics.CodeAnalysis;
using Content.Shared.Humanoid;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Species;

/// <summary>
///     vg13's skin tone (s_tone, 35 down to -185: update_body() adds it to, or takes it from, every colour of the body
///     sprite) as an SS14 skin colour: vg13's flesh colour moved by the tone. The body layers are drawn with the
///     VgSkinTone shader, which moves the sprite by how far that colour is from the flesh colour, so the sprite keeps
///     its own colours instead of being multiplied. 0 is vg13's lightest (1/220), 100 its darkest (220/220).
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class VgTonedSkinColoration : ISkinColorationStrategy
{
    /// <summary>vg13's default flesh colour, rgb(255, 202, 149); the shader has the same.</summary>
    public static readonly Color Flesh = new(255, 202, 149);

    public SkinColorationStrategyInput InputType => SkinColorationStrategyInput.Unary;

    /// <summary>vg13 s_tone of a slider value.</summary>
    public static float Tone(float unary)
    {
        return 35f - Math.Clamp(unary, 0f, 100f) * 2.2f;
    }

    public Color FromUnary(float unary)
    {
        var tone = Tone(unary) / 255f;
        return new Color(
            Math.Clamp(Flesh.R + tone, 0f, 1f),
            Math.Clamp(Flesh.G + tone, 0f, 1f),
            Math.Clamp(Flesh.B + tone, 0f, 1f));
    }

    public float ToUnary(Color color)
    {
        // Green is the one channel no tone clamps.
        var tone = (color.G - Flesh.G) * 255f;
        return Math.Clamp((35f - tone) / 2.2f, 0f, 100f);
    }

    public bool VerifySkinColor(Color color, [NotNullWhen(false)] out string? reason)
    {
        var closest = FromUnary(ToUnary(color));
        const float slack = 2f / 255f;
        if (MathF.Abs(closest.R - color.R) > slack || MathF.Abs(closest.G - color.G) > slack || MathF.Abs(closest.B - color.B) > slack)
        {
            reason = "Not vg13's flesh colour moved by a skin tone.";
            return false;
        }

        reason = null;
        return true;
    }

    public Color ClosestSkinColor(Color color)
    {
        return FromUnary(ToUnary(color));
    }
}
