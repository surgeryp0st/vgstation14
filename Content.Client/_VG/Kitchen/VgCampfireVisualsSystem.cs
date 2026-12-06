using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 campfire update_icon(): the base state follows the fire; a fireplace adds fire, glow and stocking.</summary>
public sealed class VgCampfireVisualsSystem : VisualizerSystem<VgCampfireVisualsComponent>
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFadeOutComponent, ComponentStartup>(OnFadeStartup);
    }

    protected override void OnAppearanceChange(EntityUid uid, VgCampfireVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        var ent = (uid, sprite);

        if (AppearanceSystem.TryGetData<string>(uid, VgCampfireVisuals.State, out var state, args.Component) &&
            SpriteSystem.LayerMapTryGet(ent, "base", out var baseLayer, false))
        {
            SpriteSystem.LayerSetRsiState(ent, baseLayer, state);
        }

        if (SpriteSystem.LayerMapTryGet(ent, "fire", out var fireLayer, false))
        {
            var fire = AppearanceSystem.TryGetData<string>(uid, VgCampfireVisuals.Fire, out var f, args.Component) ? f : string.Empty;
            SpriteSystem.LayerSetVisible(ent, fireLayer, fire.Length > 0);
            if (fire.Length > 0)
                SpriteSystem.LayerSetRsiState(ent, fireLayer, fire);
        }

        if (SpriteSystem.LayerMapTryGet(ent, "glow", out var glowLayer, false))
        {
            SpriteSystem.LayerSetVisible(ent, glowLayer,
                AppearanceSystem.TryGetData<bool>(uid, VgCampfireVisuals.Glow, out var glow, args.Component) && glow);
        }

        if (SpriteSystem.LayerMapTryGet(ent, "stocking", out var stockingLayer, false))
        {
            SpriteSystem.LayerSetVisible(ent, stockingLayer,
                AppearanceSystem.TryGetData<bool>(uid, VgCampfireVisuals.Stocking, out var stocking, args.Component) && stocking);
        }
    }

    private void OnFadeStartup(Entity<VgFadeOutComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Start = _timing.CurTime;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgFadeOutComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var fade, out var sprite))
        {
            var left = 1 - (float) (now - fade.Start).TotalSeconds / MathF.Max(fade.Duration, 0.01f);
            SpriteSystem.SetColor((uid, sprite), sprite.Color.WithAlpha(Math.Clamp(left, 0, 1)));
        }
    }
}
