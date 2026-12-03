using Content.Shared._VG.Medical;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13 IV drip icon: hooked or not, the mode, and the container's filling in its colour.
/// </summary>
public sealed class VgIVDripSystem : SharedVgIVDripSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgIVDripComponent, AppearanceChangeEvent>(OnAppearanceChange);
    }

    private void OnAppearanceChange(Entity<VgIVDripComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        var sprite = (ent.Owner, args.Sprite);
        if (_appearance.TryGetData<string>(ent, VgIVDripVisuals.State, out var state, args.Component))
            _sprite.LayerSetRsiState(sprite, VgIVDripLayers.Base, state);

        if (!_appearance.TryGetData<string>(ent, VgIVDripVisuals.Filling, out var filling, args.Component) ||
            string.IsNullOrEmpty(filling))
        {
            _sprite.LayerSetVisible(sprite, VgIVDripLayers.Filling, false);
            return;
        }

        _sprite.LayerSetRsiState(sprite, VgIVDripLayers.Filling, filling);
        if (_appearance.TryGetData<Color>(ent, VgIVDripVisuals.FillingColor, out var color, args.Component))
            _sprite.LayerSetColor(sprite, VgIVDripLayers.Filling, color);
        _sprite.LayerSetVisible(sprite, VgIVDripLayers.Filling, true);
    }
}
