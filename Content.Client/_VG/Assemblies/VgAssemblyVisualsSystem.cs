using Content.Shared._VG.Assemblies;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Assemblies;

/// <summary>
///     The infrared emitter's lens points the way it faces (vg13's infrared_aim and infrared_on overlays take its dir),
///     and an infrared (invisible) beam isn't drawn.
/// </summary>
public sealed class VgAssemblyVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgInfraredComponent, ComponentStartup>((uid, comp, _) => UpdateLens((uid, comp)));
        SubscribeLocalEvent<VgInfraredComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateLens((uid, comp)));
        SubscribeLocalEvent<VgInfraredBeamComponent, ComponentStartup>((uid, comp, _) => UpdateBeam((uid, comp)));
        SubscribeLocalEvent<VgInfraredBeamComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateBeam((uid, comp)));
    }

    private void UpdateLens(Entity<VgInfraredComponent> ent)
    {
        if (!TryComp(ent, out SpriteComponent? sprite))
            return;
        foreach (var key in new[] { "aim", "on" })
        {
            if (_sprite.LayerMapTryGet((ent, sprite), key, out var layer, false))
                _sprite.LayerSetDirOffset((ent, sprite), layer, DirOffset(ent.Comp.Direction));
        }
    }

    // A 4-direction layer drawn on an item that faces south: offset it to the lens's direction.
    private static SpriteComponent.DirectionOffset DirOffset(Direction dir) => dir switch
    {
        Direction.North => SpriteComponent.DirectionOffset.Flip,
        Direction.East => SpriteComponent.DirectionOffset.CounterClockwise,
        Direction.West => SpriteComponent.DirectionOffset.Clockwise,
        _ => SpriteComponent.DirectionOffset.None,
    };

    private void UpdateBeam(Entity<VgInfraredBeamComponent> ent)
    {
        if (TryComp(ent, out SpriteComponent? sprite))
            _sprite.SetVisible((ent, sprite), ent.Comp.Visible);
    }
}
