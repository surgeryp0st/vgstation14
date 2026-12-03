using Content.Shared._VG.Lighting;
using Content.Shared.Light;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Lighting;

public sealed class VgLightTintSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgLightTintComponent, AppearanceChangeEvent>(OnAppearanceChange);
    }

    private void OnAppearanceChange(Entity<VgLightTintComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null ||
            !_appearance.TryGetData<PoweredLightState>(ent, PoweredLightVisuals.BulbState, out var state, args.Component))
        {
            return;
        }

        var color = state == PoweredLightState.On && TryComp<PointLightComponent>(ent, out var light)
            ? light.Color
            : Color.White;
        _sprite.SetColor((ent, args.Sprite), color);
    }
}
