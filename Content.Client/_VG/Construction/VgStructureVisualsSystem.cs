using Content.Shared._VG.Construction;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Construction;

/// <summary>
///     Draws vg13 girders, machine and computer frames, and opened reinforced walls as the server set them: a girder's state on its first layer, a
///     wall's r_wall-[d_state] on a layer over the smoothed wall.
/// </summary>
public sealed class VgStructureVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string WallKey = "vg-wall-dstate";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGirderComponent, AppearanceChangeEvent>(OnState);
        SubscribeLocalEvent<VgMachineFrameComponent, AppearanceChangeEvent>(OnState);
        SubscribeLocalEvent<VgComputerFrameComponent, AppearanceChangeEvent>(OnState);
        SubscribeLocalEvent<VgAirlockAssemblyComponent, AppearanceChangeEvent>(OnState);
        SubscribeLocalEvent<VgWallComponent, AppearanceChangeEvent>(OnWall);
    }

    /// <summary>Girders and machine and computer frames: the state the server set, on the first layer.</summary>
    private void OnState<T>(Entity<T> ent, ref AppearanceChangeEvent args) where T : IComponent
    {
        if (args.Sprite is { } sprite &&
            _appearance.TryGetData<string>(ent, VgStructureVisuals.State, out var state, args.Component))
            _sprite.LayerSetRsiState((ent.Owner, sprite), 0, state);
    }

    private void OnWall(Entity<VgWallComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        Entity<SpriteComponent?> spr = (ent.Owner, sprite);
        _appearance.TryGetData<string>(ent, VgStructureVisuals.State, out var state, args.Component);

        if (!_sprite.LayerMapTryGet(spr, WallKey, out var layer, false))
        {
            if (string.IsNullOrEmpty(state))
                return;
            layer = _sprite.AddRsiLayer(spr, state);
            _sprite.LayerMapSet(spr, WallKey, layer);
        }

        _sprite.LayerSetVisible(spr, layer, !string.IsNullOrEmpty(state));
        if (!string.IsNullOrEmpty(state))
            _sprite.LayerSetRsiState(spr, layer, state);
    }
}
