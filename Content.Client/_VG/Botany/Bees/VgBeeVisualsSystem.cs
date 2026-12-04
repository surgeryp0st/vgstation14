using Content.Shared._VG.Botany.Bees;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Botany.Bees;

/// <summary>vg13 bee update_icon(): the swarm's state and the queen overlay.</summary>
public sealed class VgBeeVisualsSystem : VisualizerSystem<VgBeeSwarmVisualsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgBeeSwarmVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        var sprite = (uid, args.Sprite);
        if (AppearanceSystem.TryGetData<string>(uid, VgBeeVisuals.State, out var state, args.Component))
            SpriteSystem.LayerSetRsiState(sprite, "base", state);
        AppearanceSystem.TryGetData<string>(uid, VgBeeVisuals.Queen, out var queen, args.Component);
        SpriteSystem.LayerSetVisible(sprite, "queen", !string.IsNullOrEmpty(queen));
        if (!string.IsNullOrEmpty(queen))
            SpriteSystem.LayerSetRsiState(sprite, "queen", queen);
    }
}

/// <summary>vg13 apiary update_icon(): the body, and honey in the honey's colour.</summary>
public sealed class VgApiaryVisualsSystem : VisualizerSystem<VgApiaryVisualsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgApiaryVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        var sprite = (uid, args.Sprite);
        if (AppearanceSystem.TryGetData<string>(uid, VgApiaryVisuals.State, out var state, args.Component))
            SpriteSystem.LayerSetRsiState(sprite, "base", state);
        if (!SpriteSystem.LayerMapTryGet(sprite, "honey", out _, false))
            return;
        AppearanceSystem.TryGetData<string>(uid, VgApiaryVisuals.Honey, out var honey, args.Component);
        SpriteSystem.LayerSetVisible(sprite, "honey", !string.IsNullOrEmpty(honey));
        if (string.IsNullOrEmpty(honey))
            return;
        SpriteSystem.LayerSetRsiState(sprite, "honey", honey);
        if (AppearanceSystem.TryGetData<Color>(uid, VgApiaryVisuals.HoneyColor, out var color, args.Component))
            SpriteSystem.LayerSetColor(sprite, "honey", color);
    }
}
