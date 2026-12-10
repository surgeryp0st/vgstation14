// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Client.Power.APC;
using Content.Shared._VG.Power;
using Content.Shared.APC;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Power;

/// <summary>
///     vg13 update_icon(): a broken APC is its apc-b icon alone, with no screen, lights or glow, so the whole APC under
///     it is hidden.
/// </summary>
public sealed class VgApcVisualizerSystem : EntitySystem
{
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string BaseLayer = "vgApcBase";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgApcBuildComponent, AppearanceChangeEvent>(OnAppearance, after: [typeof(ApcVisualizerSystem)]);
    }

    private void OnAppearance(Entity<VgApcBuildComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        var shown = !ent.Comp.Broken;
        _sprite.LayerSetVisible((ent.Owner, sprite), BaseLayer, shown);
        _sprite.LayerSetVisible((ent.Owner, sprite), ApcVisualLayers.ChargeState, shown);
        if (!shown)
            _sprite.LayerSetVisible((ent.Owner, sprite), ApcVisualLayers.Equipment, false);
        _lights.SetEnabled(ent, shown);
    }
}
