using Content.Shared._VG.Storage;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Storage;

/// <summary>vg13 plant bag: its icon_state is the chosen colour.</summary>
public sealed class VgPlantBagVisualsSystem : VisualizerSystem<VgPlantBagComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgPlantBagComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null || !AppearanceSystem.TryGetData<string>(uid, VgPlantBagVisuals.State, out var state, args.Component))
            return;
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), "base", state);
    }
}
