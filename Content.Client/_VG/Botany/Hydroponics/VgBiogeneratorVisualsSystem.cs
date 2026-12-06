using Content.Shared._VG.Botany.Hydroponics;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Botany.Hydroponics;

/// <summary>Draws a vg13 biogenerator's icon_state from the server.</summary>
public sealed class VgBiogeneratorVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBiogeneratorComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgBiogeneratorComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgBiogeneratorComponent comp)
    {
        if (TryComp<SpriteComponent>(uid, out var sprite))
            _sprite.LayerSetRsiState((uid, sprite), 0, comp.IconState);
    }
}
