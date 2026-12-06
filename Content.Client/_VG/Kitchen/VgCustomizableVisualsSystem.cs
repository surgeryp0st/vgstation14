using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     Draws a vg13 custom dish: a "[state]_filling" layer per filling (tinted, stacked 2 px apart when the dish stacks),
///     the "[state]_top" layer if it has one, or for something on a plate, the plate and the snack on it.
/// </summary>
public sealed class VgCustomizableVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_custom_";
    private const float Pixel = 1f / 32f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCustomizableComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgCustomizableComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgCustomizableComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var ent = (uid, sprite);

        // Clear the layers drawn last time.
        for (var i = 0; ; i++)
        {
            if (!_sprite.LayerMapTryGet(ent, Key + i, out var old, false))
                break;
            _sprite.RemoveLayer(ent, old);
            _sprite.LayerMapRemove(ent, Key + i);
        }

        var baseState = comp.BaseState;
        if (comp.PlateState != null)
            _sprite.LayerSetRsiState(ent, 0, comp.PlateState);

        var n = 0;
        foreach (var filling in comp.Fillings)
        {
            int layer;
            if (filling.Proto != null)
            {
                if (!_proto.HasIndex<EntityPrototype>(filling.Proto))
                    continue;
                layer = _sprite.AddTextureLayer(ent, _sprite.GetPrototypeIcon(filling.Proto).Default);
            }
            else
            {
                layer = _sprite.AddRsiLayer(ent, baseState + "_filling");
                _sprite.LayerSetColor(ent, layer, filling.Color);
            }

            _sprite.LayerSetOffset(ent, layer, new Vector2(filling.OffsetX, filling.OffsetY) * Pixel);
            _sprite.LayerMapSet(ent, Key + n++, layer);
        }

        if (comp.AddTop)
        {
            var top = _sprite.AddRsiLayer(ent, baseState + "_top");
            _sprite.LayerSetOffset(ent, top, new Vector2(0, (comp.Fillings.Count + 1) * 2) * Pixel);
            _sprite.LayerMapSet(ent, Key + n, top);
        }
    }
}
