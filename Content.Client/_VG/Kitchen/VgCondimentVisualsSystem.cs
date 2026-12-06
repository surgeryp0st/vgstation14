using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     vg13 condiment update_icon(): the sprite of its main reagent, with honey's (or a packet's) colour layer; and the
///     condiments poured on a snack, drawn from condiment_overlays.dmi where they landed.
/// </summary>
public sealed class VgCondimentVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_condiment_";
    private const string FoodKey = "vg_condiment_food_";
    private static readonly ResPath Overlays = new("/Textures/_VG/obj/condiment_overlays.rsi");
    private const float Pixel = 1f / 32f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCondimentComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgCondimentComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgCondimentOverlaysComponent, ComponentStartup>((uid, comp, _) => UpdateFood(uid, comp));
        SubscribeLocalEvent<VgCondimentOverlaysComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateFood(uid, comp));
    }

    private void Clear(Entity<SpriteComponent> ent, string key)
    {
        for (var i = 0; ; i++)
        {
            if (!_sprite.LayerMapTryGet(ent.AsNullable(), key + i, out var old, false))
                break;
            _sprite.RemoveLayer(ent.AsNullable(), old);
            _sprite.LayerMapRemove(ent.AsNullable(), key + i);
        }
    }

    private void Update(EntityUid uid, VgCondimentComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent> ent = (uid, sprite);
        Clear(ent, Key);

        _sprite.LayerSetRsiState(ent.AsNullable(), 0, comp.State);
        var n = 0;
        if (comp.ColorState != null)
            Add(ent, Key, null, comp.ColorState, comp.Color, Vector2.Zero, ref n);
        if (comp.LightState != null)
            Add(ent, Key, null, comp.LightState, Color.White, Vector2.Zero, ref n);
    }

    private void UpdateFood(EntityUid uid, VgCondimentOverlaysComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent> ent = (uid, sprite);
        Clear(ent, FoodKey);

        var n = 0;
        foreach (var overlay in comp.Overlays)
        {
            Add(ent, FoodKey, Overlays, overlay.State, overlay.Color, overlay.Offset * Pixel, ref n);
        }
    }

    private void Add(Entity<SpriteComponent> ent, string key, ResPath? rsi, string state, Color color, Vector2 offset, ref int n)
    {
        var layer = rsi is { } path
            ? _sprite.AddRsiLayer(ent.AsNullable(), state, path)
            : _sprite.AddRsiLayer(ent.AsNullable(), state);
        _sprite.LayerSetColor(ent.AsNullable(), layer, color);
        _sprite.LayerSetOffset(ent.AsNullable(), layer, offset);
        _sprite.LayerMapSet(ent.AsNullable(), key + n++, layer);
    }
}
