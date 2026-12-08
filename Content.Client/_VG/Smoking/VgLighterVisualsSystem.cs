using Content.Shared._VG.Smoking;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Smoking;

/// <summary>
///     vg13 /lighter/update_icon(): <c>[variant]</c> or <c>[variant]-on</c>, with the additive glow on top while lit.
///     The variant is picked when the lighter spawns (vg13's random colours), so a GenericVisualizer can't list it.
/// </summary>
public sealed class VgLighterVisualsSystem : VisualizerSystem<VgLighterComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgLighterComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        AppearanceSystem.TryGetData<VgFlameState>(uid, VgFlameVisuals.State, out var state, args.Component);
        var lit = state == VgFlameState.Lit;
        var ent = (uid, sprite);
        if (SpriteSystem.LayerMapTryGet(ent, VgLighterLayers.Base, out var baseLayer, false))
            SpriteSystem.LayerSetRsiState(ent, baseLayer, lit ? comp.Variant + "-on" : comp.Variant);
        if (SpriteSystem.LayerMapTryGet(ent, VgLighterLayers.Light, out var light, false))
        {
            SpriteSystem.LayerSetRsiState(ent, light, comp.LightState);
            SpriteSystem.LayerSetVisible(ent, light, lit);
        }
    }
}
