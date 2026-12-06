using Content.Shared._VG.Botany.Vines;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Botany.Vines;

/// <summary>vg13 plantsegment update_icon(): Light/Med/Hvy/Hvst[1-3], tinted red for blood-suckers and grey for woody vines.</summary>
public sealed class VgVineVisualsSystem : VisualizerSystem<VgVineComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgVineComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        if (AppearanceSystem.TryGetData<string>(uid, VgVineVisuals.State, out var state, args.Component))
            SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, state);
        if (AppearanceSystem.TryGetData<Color>(uid, VgVineVisuals.Color, out var color, args.Component))
            SpriteSystem.SetColor((uid, args.Sprite), color);
    }
}
