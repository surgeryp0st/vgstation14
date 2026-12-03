using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 apply_color(): deep fried food is drawn in the oil's colour.</summary>
public sealed partial class VgDeepFriedSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDeepFriedComponent, ComponentStartup>((uid, comp, _) => Apply((uid, comp)));
        SubscribeLocalEvent<VgDeepFriedComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Apply((uid, comp)));
    }

    private void Apply(Entity<VgDeepFriedComponent> ent)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), ent.Comp.Color);
    }
}
