using Content.Shared._VG.Preferences;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Preferences;

/// <summary>
///     Draws vg13 underwear as a sprite layer between the skin and the clothes.
/// </summary>
public sealed partial class VgUnderwearSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string LayerKey = "vg-underwear";
    private static readonly ResPath Rsi = new("/Textures/_VG/mob/underwear.rsi");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgUnderwearComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgUnderwearComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<VgUnderwearComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<VgUnderwearComponent> ent, ref ComponentStartup args)
    {
        Draw(ent);
    }

    private void OnState(Entity<VgUnderwearComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    private void OnShutdown(Entity<VgUnderwearComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemoveLayer((ent.Owner, sprite), LayerKey, false);
    }

    /// <summary>
    ///     (Re)draws the layer; also used directly by the character setup preview.
    /// </summary>
    public void Draw(Entity<VgUnderwearComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var target = new Entity<SpriteComponent?>(ent.Owner, sprite);
        _sprite.RemoveLayer(target, LayerKey, false);

        if (ent.Comp.Underwear <= 0 || ent.Comp.Underwear >= VgCharacterSettings.UnderwearCount ||
            !_sprite.LayerMapTryGet(target, HumanoidVisualLayers.UndergarmentTop, out var index, false))
        {
            return;
        }

        // vg13's states count from 1, with 1 being "None".
        var state = $"underwear{ent.Comp.Underwear + 1}_{(ent.Comp.Female ? "f" : "m")}";
        var layer = _sprite.AddLayer(target, new SpriteSpecifier.Rsi(Rsi, state), index + 1);
        _sprite.LayerMapSet(target, LayerKey, layer);
    }
}
