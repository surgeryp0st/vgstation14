using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     Draws <see cref="VgFoodCopyComponent"/>: the cereal box's ingredient at 70% on top of it, or the
///     confectionator's sugar copy in place of its own sprite.
/// </summary>
public sealed class VgFoodCopyVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_food_copy";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFoodCopyComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgFoodCopyComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgFoodCopyComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || comp.Proto == null || !_proto.HasIndex<EntityPrototype>(comp.Proto))
            return;
        var ent = (uid, sprite);
        var texture = _sprite.GetPrototypeIcon(comp.Proto).Default;

        if (comp.Replace)
        {
            _sprite.LayerSetTexture(ent, 0, texture);
            _sprite.SetColor(ent, comp.Color);
            return;
        }

        if (!_sprite.LayerMapTryGet(ent, Key, out var layer, false))
        {
            layer = _sprite.AddTextureLayer(ent, texture);
            _sprite.LayerMapSet(ent, Key, layer);
        }
        else
        {
            _sprite.LayerSetTexture(ent, layer, texture);
        }
        _sprite.LayerSetScale(ent, layer, new Vector2(comp.Scale));
        _sprite.LayerSetColor(ent, layer, comp.Color);
    }
}
