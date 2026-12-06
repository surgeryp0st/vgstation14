using Content.Shared._VG.Toys;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Toys;

/// <summary>vg13 balloon colour: the balloon is tinted, its shine and string (RESET_COLOR) aren't.</summary>
public sealed class VgBalloonVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBalloonComponent, ComponentStartup>((uid, comp, _) => Draw(uid, comp));
        SubscribeLocalEvent<VgBalloonComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Draw(uid, comp));
    }

    private void Draw(EntityUid uid, VgBalloonComponent comp)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite) && _sprite.LayerMapTryGet((uid, sprite), "balloon", out var layer, false))
            _sprite.LayerSetColor((uid, sprite), layer, comp.Color ?? Color.White);
    }
}
