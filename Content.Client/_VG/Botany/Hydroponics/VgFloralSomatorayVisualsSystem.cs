using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>vg13 floral_somatoray update_icon(): the mode's colour and glint, and the emagged overlay.</summary>
public sealed class VgFloralSomatorayVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFloralSomatorayComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgFloralSomatorayComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgFloralSomatorayComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        Entity<SpriteComponent?> ent = (uid, sprite);

        if (_sprite.LayerMapTryGet(ent, VgFloralSomatorayLayers.Color, out var color, false))
            _sprite.LayerSetColor(ent, color, VgFloralSomatorayComponent.Colors[comp.Mode]);
        if (_sprite.LayerMapTryGet(ent, VgFloralSomatorayLayers.Emagged, out var emagged, false))
            _sprite.LayerSetVisible(ent, emagged, comp.Emagged);
    }
}
