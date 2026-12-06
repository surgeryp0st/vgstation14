using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Kitchen;

/// <summary>vg13 plate update_icon(): clean or dirty, the remains in their colour, and the stack 2 px a plate.</summary>
public sealed class VgPlateVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private const string Key = "vg_plate_";
    private const float Pixel = 1f / 32f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPlateComponent, ComponentStartup>((uid, comp, _) => Update(uid, comp));
        SubscribeLocalEvent<VgPlateComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update(uid, comp));
    }

    private static string State(bool clean, Color? color) => clean || color != null ? "cleanplate" : "plate";

    private void Update(EntityUid uid, VgPlateComponent comp)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;
        var ent = (uid, sprite);

        for (var i = 0; ; i++)
        {
            if (!_sprite.LayerMapTryGet(ent, Key + i, out var old, false))
                break;
            _sprite.RemoveLayer(ent, old);
            _sprite.LayerMapRemove(ent, Key + i);
        }

        _sprite.LayerSetRsiState(ent, 0, State(comp.Clean, comp.TrashColor));
        var n = 0;
        if (!comp.Clean && comp.TrashColor is { } color)
            Add(ent, "plate-remains", color, 0, ref n);

        var offset = 2;
        foreach (var plate in comp.Stacked)
        {
            Add(ent, State(plate.Clean, plate.TrashColor), Color.White, offset, ref n);
            if (!plate.Clean && plate.TrashColor is { } remains)
                Add(ent, "plate-remains", remains, offset, ref n);
            offset += 2;
        }
    }

    private void Add(Entity<SpriteComponent> ent, string state, Color color, int offsetY, ref int n)
    {
        var layer = _sprite.AddRsiLayer(ent.AsNullable(), state);
        _sprite.LayerSetColor(ent.AsNullable(), layer, color);
        _sprite.LayerSetOffset(ent.AsNullable(), layer, new Vector2(0, offsetY * Pixel));
        _sprite.LayerMapSet(ent.AsNullable(), Key + n++, layer);
    }
}
