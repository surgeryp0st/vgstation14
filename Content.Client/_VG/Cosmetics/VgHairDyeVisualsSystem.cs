using Content.Shared._VG.Cosmetics;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Cosmetics;

/// <summary>vg13 hair_dye update_icon(): the dye's colour on its overlay.</summary>
public sealed class VgHairDyeVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgHairDyeComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgHairDyeComponent, ComponentStartup>((uid, comp, _) => Update((uid, comp)));
    }

    private void Update(Entity<VgHairDyeComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !_sprite.LayerMapTryGet((ent, sprite), "dye", out var layer, false))
            return;
        _sprite.LayerSetColor((ent, sprite), layer, ent.Comp.Color);
    }
}
