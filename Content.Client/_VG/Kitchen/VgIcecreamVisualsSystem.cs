using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 icecream update_icon(): an "icecream_color" layer in its reagents' colour.</summary>
public sealed class VgIcecreamVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_icecream";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgIcecreamComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgIcecreamComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgIcecreamComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var ent = (uid, sprite);
        if (!_sprite.LayerMapTryGet(ent, Key, out var layer, false))
        {
            layer = _sprite.AddRsiLayer(ent, "icecream_color");
            _sprite.LayerMapSet(ent, Key, layer);
        }
        _sprite.LayerSetColor(ent, layer, comp.Color);
    }
}
