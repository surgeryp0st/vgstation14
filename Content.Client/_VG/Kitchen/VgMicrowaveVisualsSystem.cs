using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Kitchen;

/// <summary>Draws a vg13 microwave's icon_state from the server.</summary>
public sealed class VgMicrowaveVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMicrowaveComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgMicrowaveComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgMicrowaveComponent comp)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.LayerSetRsiState((uid, sprite), 0, comp.IconState);
    }
}
