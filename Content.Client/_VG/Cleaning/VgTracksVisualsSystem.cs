using Content.Shared._VG.Cleaning;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Cleaning;

/// <summary>
///     vg13 tracks update_icon(): a mark for each way the tracks came in (the coming state) and went out (the going
///     state), facing that way, in the colour that made it. The sprite doesn't rotate, so each layer's direction is
///     pinned by its offset from south.
/// </summary>
public sealed class VgTracksVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTracksComponent, ComponentStartup>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgTracksComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update((uid, comp)));
    }

    private void Update(Entity<VgTracksComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        for (var i = 0; i < ent.Comp.Tracks.Length; i++)
        {
            var key = $"vg-track-{i}";
            var color = ent.Comp.Tracks[i];
            if (color.A <= 0)
            {
                if (_sprite.LayerMapTryGet((ent, sprite), key, out var hidden, false))
                    _sprite.LayerSetVisible((ent, sprite), hidden, false);
                continue;
            }

            var going = i >= 4;
            var state = going ? ent.Comp.GoingState ?? ent.Comp.ComingState : ent.Comp.ComingState;
            var layer = _sprite.LayerMapReserve((ent, sprite), key);
            _sprite.LayerSetRsiState((ent, sprite), layer, state);
            _sprite.LayerSetColor((ent, sprite), layer, color);
            _sprite.LayerSetDirOffset((ent, sprite), layer, Offset(VgTracksComponent.Facing(i)));
            _sprite.LayerSetVisible((ent, sprite), layer, true);
        }
    }

    /// <summary>
    ///     The offset that turns a south-facing sprite to face <paramref name="dir"/>.
    /// </summary>
    private static SpriteComponent.DirectionOffset Offset(Direction dir)
    {
        return dir switch
        {
            Direction.North => SpriteComponent.DirectionOffset.Flip,
            Direction.East => SpriteComponent.DirectionOffset.CounterClockwise,
            Direction.West => SpriteComponent.DirectionOffset.Clockwise,
            _ => SpriteComponent.DirectionOffset.None,
        };
    }
}
