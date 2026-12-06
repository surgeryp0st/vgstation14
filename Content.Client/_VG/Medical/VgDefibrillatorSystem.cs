using Content.Shared._VG.Medical;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Medical;

/// <summary>
///     vg13 defibrillator icon: the state update_icon() picked, and the emag overlay.
/// </summary>
public sealed class VgDefibrillatorSystem : SharedVgDefibrillatorSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDefibrillatorComponent, AppearanceChangeEvent>(OnAppearanceChange);
    }

    private void OnAppearanceChange(Entity<VgDefibrillatorComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (_appearance.TryGetData<string>(ent, VgDefibVisuals.State, out var state, args.Component))
            _sprite.LayerSetRsiState((ent.Owner, args.Sprite), VgDefibLayers.Base, state);

        _appearance.TryGetData<bool>(ent, VgDefibVisuals.Emagged, out var emagged, args.Component);
        _sprite.LayerSetVisible((ent.Owner, args.Sprite), VgDefibLayers.Emag, emagged);
    }
}
