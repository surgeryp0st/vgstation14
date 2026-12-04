using Content.Shared._VG.Cosmetics;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Cosmetics;

/// <summary>
///     Draws vg13 makeup (makeup.dmi) over the face, in vg13's order (face paint, lipstick, eyeshadow), and a
///     lipstick's open icon.
/// </summary>
public sealed class VgMakeupVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath Rsi = new("/Textures/_VG/mob/makeup.rsi");
    private static readonly string[] Keys = { "vg-makeup-face", "vg-makeup-lips", "vg-makeup-eyes" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMakeupComponent, ComponentStartup>((uid, comp, _) => Draw((uid, comp)));
        SubscribeLocalEvent<VgMakeupComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Draw((uid, comp)));
        SubscribeLocalEvent<VgMakeupComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VgCosmeticComponent, ComponentStartup>((uid, comp, _) => DrawItem((uid, comp)));
        SubscribeLocalEvent<VgCosmeticComponent, AfterAutoHandleStateEvent>((uid, comp, _) => DrawItem((uid, comp)));
    }

    private void OnShutdown(Entity<VgMakeupComponent> ent, ref ComponentShutdown args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;
        foreach (var key in Keys)
        {
            _sprite.RemoveLayer((ent.Owner, sprite), key, false);
        }
    }

    private void Draw(Entity<VgMakeupComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;
        var target = new Entity<SpriteComponent?>(ent.Owner, sprite);
        foreach (var key in Keys)
        {
            _sprite.RemoveLayer(target, key, false);
        }

        if (!_sprite.LayerMapTryGet(target, HumanoidVisualLayers.Eyes, out var index, false)
            && !_sprite.LayerMapTryGet(target, HumanoidVisualLayers.Head, out index, false))
            return;

        var states = new[]
        {
            ent.Comp.Face is { } face ? $"facepaint_{face}_s" : null,
            ent.Comp.Lips is { } lips ? $"lips_{lips}_s" : null,
            ent.Comp.Eyes is { } eyes ? $"eyeshadow_{eyes}_light_s" : null,
        };
        for (var i = 0; i < states.Length; i++)
        {
            if (states[i] is not { } state)
                continue;
            index++;
            var layer = _sprite.AddLayer(target, new SpriteSpecifier.Rsi(Rsi, state), index);
            _sprite.LayerMapSet(target, Keys[i], layer);
        }
    }

    /// <summary>vg13 lipstick attack_self(): open, it shows its colour.</summary>
    private void DrawItem(Entity<VgCosmeticComponent> ent)
    {
        if (ent.Comp.Kind != VgCosmeticKind.Lipstick || !TryComp<SpriteComponent>(ent, out var sprite))
            return;
        _sprite.LayerSetRsiState((ent.Owner, sprite), 0, ent.Comp.Open ? $"lipstick_{ent.Comp.Colour}" : "lipstick");
    }
}
