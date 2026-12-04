using Content.Shared._VG.Chemistry;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Chemistry;

/// <summary>vg13 atom <c>color</c> from colorful reagent: the whole sprite is drawn in it.</summary>
public sealed class VgReagentColorVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgReagentColorComponent, ComponentStartup>((uid, comp, _) => Apply((uid, comp)));
        SubscribeLocalEvent<VgReagentColorComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Apply((uid, comp)));
    }

    private void Apply(Entity<VgReagentColorComponent> ent)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
    }
}
