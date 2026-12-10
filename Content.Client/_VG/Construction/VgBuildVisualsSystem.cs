using Content.Shared._VG.Construction;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Construction;

/// <summary>
///     Draws a staged build as the server set it: the stage's sprite on the first layer, and the parts put in so far
///     as overlays from the same RSI.
/// </summary>
public sealed class VgBuildVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string OverlayKey = "vg-build-overlay";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBuildComponent, AppearanceChangeEvent>(OnAppearance);
    }

    private void OnAppearance(Entity<VgBuildComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        Entity<SpriteComponent?> spr = (ent.Owner, sprite);

        var rsi = sprite.BaseRSI?.Path;
        if (_appearance.TryGetData<string>(ent, VgBuildVisuals.Sprite, out var path, args.Component))
            rsi = new ResPath(path);
        if (rsi is not { } rsiPath)
            return;

        if (_appearance.TryGetData<string>(ent, VgBuildVisuals.State, out var state, args.Component))
            _sprite.LayerSetSprite(spr, 0, new SpriteSpecifier.Rsi(rsiPath, state));

        for (var i = 0; _sprite.RemoveLayer(spr, $"{OverlayKey}-{i}", false); i++)
        {
        }

        if (!_appearance.TryGetData<string>(ent, VgBuildVisuals.Overlays, out var overlays, args.Component))
            return;
        var n = 0;
        foreach (var overlay in overlays.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var index = _sprite.AddRsiLayer(spr, overlay, rsiPath);
            _sprite.LayerMapSet(spr, $"{OverlayKey}-{n++}", index);
        }
    }
}
