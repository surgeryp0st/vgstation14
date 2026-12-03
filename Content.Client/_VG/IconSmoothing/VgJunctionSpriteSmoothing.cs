using Content.Client.IconSmoothing;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.IconSmoothing;

/// <summary>
///     vg13 smoothwall.dm: the icon state is the base plus the junction, the BYOND dirs (north 1, south 2, east 4,
///     west 8) of the cardinal neighbours it smooths with, e.g. "metal" + 5 for a wall joined north and east.
/// </summary>
public sealed partial class VgJunctionSpriteSmoothing : ISpriteSmoothState
{
    [DataField(required: true)]
    public string Base { get; set; } = default!;

    [DataField(required: true)]
    public HashSet<string> Mask { get; set; } = default!;

    [DataField]
    public string LayerKey { get; set; } = "vgJunction";

    [DataField]
    public int? Index { get; set; }

    [DataField]
    public ProtoId<ShaderPrototype>? Shader { get; set; }

    public void InitializeStates(Entity<SpriteComponent> entity, SpriteSystem sprite)
    {
        sprite.LayerMapSet(entity.AsNullable(), LayerKey, sprite.AddRsiLayer(entity.AsNullable(), Base + 0, index: Index));
    }

    public IEnumerable<SpriteLayer> EnumerateStates(HashSet<string>?[] layers, Entity<SpriteComponent> entity, SpriteSystem sprite)
    {
        // The neighbours come indexed by Direction: south 0, east 2, north 4, west 6.
        var junction = 0;
        if (Joins(layers[(int) Direction.North]))
            junction |= 1;
        if (Joins(layers[(int) Direction.South]))
            junction |= 2;
        if (Joins(layers[(int) Direction.East]))
            junction |= 4;
        if (Joins(layers[(int) Direction.West]))
            junction |= 8;

        yield return new SpriteLayer(LayerKey, Base + junction);
    }

    private bool Joins(HashSet<string>? keys)
    {
        return keys != null && keys.Overlaps(Mask);
    }
}
