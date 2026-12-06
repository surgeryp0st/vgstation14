using Content.Shared._VG.Chemistry;
using Content.Shared.Chemistry;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Chemistry;

/// <summary>
///     vg13 syringe update_icon(): the plunger at the volume rounded to 5 (anything under 5 shows 5), the fill in the
///     reagents' colour, and the draw/inject overlay while a mob has it; "broken" alone once broken.
/// </summary>
public sealed class VgSyringeVisualsSystem : VisualizerSystem<VgSyringeComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgSyringeComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        var sprite = (uid, args.Sprite);
        // Syringes drawn with SS14's sprite (the mini syringe) keep it.
        if (!SpriteSystem.LayerMapTryGet(sprite, "base", out _, false))
            return;

        AppearanceSystem.TryGetData<bool>(uid, VgSyringeVisuals.Broken, out var broken, args.Component);
        if (broken)
        {
            SpriteSystem.LayerSetRsiState(sprite, "base", "broken");
            SpriteSystem.LayerSetVisible(sprite, "fill", false);
            SpriteSystem.LayerSetVisible(sprite, "mode", false);
            return;
        }

        AppearanceSystem.TryGetData<float>(uid, SolutionContainerVisuals.FillFraction, out var fraction, args.Component);
        AppearanceSystem.TryGetData<bool>(uid, VgSyringeVisuals.Held, out var held, args.Component);
        AppearanceSystem.TryGetData<bool>(uid, VgSyringeVisuals.Draw, out var draw, args.Component);
        var step = component.RoundTo;
        var volume = fraction * component.Volume;
        var rounded = (int) MathF.Round(volume / step, MidpointRounding.AwayFromZero) * step;
        if (component.Fill && volume > 0 && rounded < step)
            rounded = step;
        rounded = Math.Clamp(rounded, 0, (int) component.Volume / step * step);

        if (!component.Fill)
        {
            // vg13 giant syringe: "d50"/"i0" while held, "50"/"0" otherwise.
            SpriteSystem.LayerSetRsiState(sprite, "base", held ? $"{(draw ? "d" : "i")}{rounded}" : rounded.ToString());
            SpriteSystem.LayerSetVisible(sprite, "fill", false);
            SpriteSystem.LayerSetVisible(sprite, "mode", false);
            return;
        }

        SpriteSystem.LayerSetRsiState(sprite, "base", rounded.ToString());
        SpriteSystem.LayerSetVisible(sprite, "fill", rounded > 0);
        if (rounded > 0)
        {
            SpriteSystem.LayerSetRsiState(sprite, "fill", $"syringe{rounded}");
            if (AppearanceSystem.TryGetData<Color>(uid, SolutionContainerVisuals.Color, out var color, args.Component))
                SpriteSystem.LayerSetColor(sprite, "fill", color);
        }

        SpriteSystem.LayerSetVisible(sprite, "mode", held);
        if (held)
            SpriteSystem.LayerSetRsiState(sprite, "mode", draw ? "draw" : "inject");
    }
}
