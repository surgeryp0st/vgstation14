using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     vg13 load_food_appearance(): a spoonful is the spoon-fillings overlay in the food's colour; a forkful is the food
///     itself at half size on the fork's tines (vg13 Scale(16,16) at pixel 8,17).
/// </summary>
public sealed class VgUtensilVisualsSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_utensil_food";
    private const string Fillings = "spoon-fillings";
    private static readonly ResPath Rsi = new("_VG/obj/kitchen.rsi");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgUtensilComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgUtensilComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private void Update(EntityUid uid, VgUtensilComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var ent = (uid, sprite);

        if (!_sprite.LayerMapTryGet(ent, Key, out var layer, false))
        {
            layer = _sprite.AddLayer(ent, new SpriteSpecifier.Rsi(Rsi, Fillings));
            _sprite.LayerMapSet(ent, Key, layer);
        }

        if (comp.Loaded == null)
        {
            _sprite.LayerSetVisible(ent, layer, false);
            return;
        }

        _sprite.LayerSetVisible(ent, layer, true);
        if (comp.Liquid || comp.LoadedProto is not { } proto || !_proto.HasIndex<EntityPrototype>(proto))
        {
            _sprite.LayerSetRsi(ent, layer, Rsi);
            _sprite.LayerSetRsiState(ent, layer, Fillings);
            _sprite.LayerSetScale(ent, layer, Vector2.One);
            _sprite.LayerSetOffset(ent, layer, Vector2.Zero);
            _sprite.LayerSetColor(ent, layer, comp.Color);
            return;
        }

        _sprite.LayerSetTexture(ent, layer, _sprite.GetPrototypeIcon(proto).Default);
        _sprite.LayerSetScale(ent, layer, new Vector2(0.5f));
        _sprite.LayerSetOffset(ent, layer, new Vector2(0, 9f / 32f));
        _sprite.LayerSetColor(ent, layer, Color.White);
    }
}
