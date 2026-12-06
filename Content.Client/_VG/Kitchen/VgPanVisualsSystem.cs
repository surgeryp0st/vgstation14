using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     vg13 pan update_icon(): the reagent filling in its colour, the ingredients at half size, and the pan's front
///     drawn over them.
/// </summary>
public sealed class VgPanVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_pan_";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPanComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgPanComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgPanComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent?> ent = (uid, sprite);

        for (var i = 0; ; i++)
        {
            if (!_sprite.LayerMapTryGet(ent, Key + i, out var old, false))
                break;
            _sprite.RemoveLayer(ent, old);
            _sprite.LayerMapRemove(ent, Key + i);
        }

        var n = 0;
        if (comp.Fill != null)
        {
            var layer = _sprite.AddRsiLayer(ent, comp.Fill);
            _sprite.LayerSetColor(ent, layer, comp.FillColor);
            _sprite.LayerMapSet(ent, Key + n++, layer);
        }

        if (comp.Shown.Count == 0)
            return;

        foreach (var id in comp.Shown)
        {
            if (!_proto.HasIndex<EntityPrototype>(id))
                continue;
            var layer = _sprite.AddTextureLayer(ent, _sprite.GetPrototypeIcon(id).Default);
            _sprite.LayerSetScale(ent, layer, new Vector2(0.5f));
            _sprite.LayerMapSet(ent, Key + n++, layer);
        }

        var front = _sprite.AddRsiLayer(ent, "pan_front");
        _sprite.LayerMapSet(ent, Key + n, front);
    }
}
