// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Engine;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Engine;

/// <summary>
///     vg13's antimatter engine icons: the control unit's state and jar overlay, a reactor section's state and core
///     glow, a fuel jar's gauge.
/// </summary>
public sealed class VgAntimatterVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAmControlComponent, AppearanceChangeEvent>((uid, _, ref args) => OnAppearance(uid, ref args));
        SubscribeLocalEvent<VgAmShieldingComponent, AppearanceChangeEvent>((uid, _, ref args) => OnAppearance(uid, ref args));
        SubscribeLocalEvent<VgAmContainmentComponent, AppearanceChangeEvent>((uid, _, ref args) => OnAppearance(uid, ref args));
    }

    private void OnAppearance(EntityUid uid, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        Entity<SpriteComponent?> ent = (uid, sprite);
        if (_appearance.TryGetData<string>(uid, VgAntimatterVisuals.State, out var state, args.Component))
            _sprite.LayerSetRsiState(ent, VgAntimatterLayers.Base, state);
        if (_appearance.TryGetData<string>(uid, VgAntimatterVisuals.Jar, out var jar, args.Component))
        {
            _sprite.LayerSetVisible(ent, VgAntimatterLayers.Overlay, jar != "");
            if (jar != "")
                _sprite.LayerSetRsiState(ent, VgAntimatterLayers.Overlay, jar);
        }
        if (_appearance.TryGetData<bool>(uid, VgAntimatterVisuals.CoreGlow, out var glow, args.Component))
            _sprite.LayerSetVisible(ent, VgAntimatterLayers.Overlay, glow);
        if (_appearance.TryGetData<int>(uid, VgAntimatterVisuals.Gauge, out var gauge, args.Component))
            _sprite.LayerSetRsiState(ent, VgAntimatterLayers.Overlay, $"gauge_{gauge}");
    }
}
