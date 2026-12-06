using Content.Shared._VG.Body;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Body;

public sealed class VgBodySystem : SharedVgBodySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string HuskLayer = "vg_husk";
    private static readonly SpriteSpecifier.Rsi HuskOverlay = new(new ResPath("_VG/mob/human_races/husk.rsi"), "overlay_husk");

    protected override void BodyStateHandled(Entity<VgBodyComponent> ent)
    {
        UpdateHusk(ent);
    }

    /// <summary>
    ///     vg13 update_body(): a husk with a head gets overlay_husk over its body, under its clothes. It sits above the
    ///     limbs and below the underwear here, where vg13 bakes it into the body icon.
    /// </summary>
    private void UpdateHusk(Entity<VgBodyComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var show = ent.Comp.Husk && ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting;
        if (!_sprite.LayerMapTryGet((ent, sprite), HuskLayer, out var index, false))
        {
            if (!show)
                return;

            int? at = _sprite.LayerMapTryGet((ent, sprite), HumanoidVisualLayers.UndergarmentBottom, out var under, false)
                ? under
                : null;
            index = _sprite.AddLayer((ent, sprite), HuskOverlay, at);
            _sprite.LayerMapSet((ent, sprite), HuskLayer, index);
        }

        _sprite.LayerSetVisible((ent, sprite), index, show);
    }
}
