using System.Numerics;
using Content.Shared._VG.Guns;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Guns;

/// <summary>
///     Draws what is on a vg13 gun (<see cref="VgGunPartsComponent"/>): the mounted silencer at the gun's barrel end,
///     the telescopic sight, and on MAG_OVERLAYS guns the magazine.
/// </summary>
public sealed class VgGunPartsVisualizerSystem : VisualizerSystem<VgGunPartsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, VgGunPartsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        Entity<SpriteComponent?> ent = (uid, sprite);
        AppearanceSystem.TryGetData<string>(uid, VgGunPartVisuals.Magazine, out var magazine, args.Component);
        AppearanceSystem.TryGetData<int>(uid, VgGunPartVisuals.MagazineX, out var magX, args.Component);
        AppearanceSystem.TryGetData<int>(uid, VgGunPartVisuals.MagazineY, out var magY, args.Component);
        // vg13: pixel_x -= magoffsetx, pixel_y -= magoffsety
        Overlay(ent, component, VgGunPartVisuals.Magazine, magazine, new Vector2(-magX, -magY) / 32f, true);

        AppearanceSystem.TryGetData<string>(uid, VgGunPartVisuals.Silencer, out var silencer, args.Component);
        var offset = component.SilencerOffset ?? Vector2i.Zero;
        Overlay(ent, component, VgGunPartVisuals.Silencer, silencer, new Vector2(offset.X, offset.Y) / 32f, true);

        AppearanceSystem.TryGetData<bool>(uid, VgGunPartVisuals.Scope, out var scope, args.Component);
        Overlay(ent, component, VgGunPartVisuals.Scope, scope ? component.ScopeOverlay : null, Vector2.Zero, false);
    }

    private void Overlay(Entity<SpriteComponent?> ent, VgGunPartsComponent component, VgGunPartVisuals key, string? state,
        Vector2 offset, bool parts)
    {
        var has = SpriteSystem.LayerMapTryGet(ent, key, out var layer, false);
        if (string.IsNullOrEmpty(state))
        {
            if (has)
                SpriteSystem.LayerSetVisible(ent, layer, false);
            return;
        }

        if (!has)
        {
            layer = SpriteSystem.LayerMapReserve(ent, key);
        }

        if (parts && component.Sprite is { } rsi)
            SpriteSystem.LayerSetRsi(ent, layer, rsi, state);
        else
            SpriteSystem.LayerSetRsiState(ent, layer, state);

        SpriteSystem.LayerSetOffset(ent, layer, offset);
        SpriteSystem.LayerSetVisible(ent, layer, true);
    }
}
