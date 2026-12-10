// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Engine;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Engine;

/// <summary>A particle accelerator part's icon state, as vg13's update_icon() names it, and its glow.</summary>
public sealed class VgParticleAcceleratorVisualsSystem : VisualizerSystem<VgParticleAcceleratorPartComponent>
{
    [Dependency] private PointLightSystem _light = default!;

    protected override void OnAppearanceChange(EntityUid uid, VgParticleAcceleratorPartComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;
        if (AppearanceSystem.TryGetData<string>(uid, VgParticleAcceleratorVisuals.State, out var state, args.Component))
            SpriteSystem.LayerSetRsiState((uid, args.Sprite), 0, state);
        if (AppearanceSystem.TryGetData<bool>(uid, VgParticleAcceleratorVisuals.Light, out var light, args.Component) &&
            TryComp<PointLightComponent>(uid, out var pointLight))
            _light.SetEnabled(uid, light, pointLight);
    }
}
