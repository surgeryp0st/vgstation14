using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Kitchen;

/// <summary>Draws a vg13 gibber's overlay from the server.</summary>
public sealed class VgGibberVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGibberComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgGibberComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgGibberComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) ||
            !_sprite.LayerMapTryGet((uid, sprite), VgGibberVisualLayers.Overlay, out var layer, false))
        {
            return;
        }

        _sprite.LayerSetVisible((uid, sprite), layer, comp.Overlay != null);
        if (comp.Overlay != null)
            _sprite.LayerSetRsiState((uid, sprite), layer, comp.Overlay);
    }
}
