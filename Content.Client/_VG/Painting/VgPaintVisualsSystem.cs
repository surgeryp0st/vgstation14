using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Shared._VG.Painting;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VG.Painting;

/// <summary>
///     Draws vg13 paint: coats and strokes on floors and walls in the shape of what they're on (a stroke is its mask
///     filled with the floor's look, BYOND's BLEND_INSET_OVERLAY, put together here), and the paint on brushes, rollers
///     and buckets, held and worn.
/// </summary>
public sealed class VgPaintVisualsSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _resources = default!;
    [Dependency] private ItemSystem _item = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath PaintRsi = new("/Textures/_VG/turf/paint.rsi");
    private const string LayerPrefix = "vgpaint-";
    private const string WallLayer = "vgJunction";

    private readonly Dictionary<(string Terrain, string Mask, Direction Dir), Texture?> _strokes = new();
    private readonly Dictionary<string, Image<Rgba32>?> _images = new();

    /// <summary>The terrain each painted entity was last drawn with, to redraw when a wall's sprite changes.</summary>
    private readonly Dictionary<EntityUid, string?> _drawnOn = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgPaintedComponent, ComponentStartup>((uid, comp, _) => Redraw((uid, comp)));
        SubscribeLocalEvent<VgPaintedComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Redraw((uid, comp)));
        SubscribeLocalEvent<VgPaintedComponent, ComponentShutdown>(OnPaintedShutdown);

        SubscribeLocalEvent<VgPaintToolComponent, AfterAutoHandleStateEvent>(OnToolState);
        SubscribeLocalEvent<VgPaintToolComponent, ComponentStartup>((uid, comp, _) => UpdateTool((uid, comp)));
        SubscribeLocalEvent<VgPaintToolComponent, GetInhandVisualsEvent>(OnToolInhand, after: [typeof(ItemSystem)]);

        SubscribeLocalEvent<VgPaintBucketComponent, AfterAutoHandleStateEvent>(OnBucketState);
        SubscribeLocalEvent<VgPaintBucketComponent, ComponentStartup>((uid, comp, _) => UpdateBucket((uid, comp)));
        SubscribeLocalEvent<VgPaintBucketComponent, GetInhandVisualsEvent>(OnBucketInhand, after: [typeof(ItemSystem)]);
        SubscribeLocalEvent<VgPaintBucketComponent, GetEquipmentVisualsEvent>(OnBucketWorn, after: [typeof(ClientClothingSystem)]);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // A wall's look changes with the walls it joins; redraw its paint when it does.
        var query = EntityQueryEnumerator<VgPaintedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var painted, out var sprite))
        {
            if (painted.Floor || painted.Layers.Count == 0)
                continue;
            if (_drawnOn.GetValueOrDefault(uid) != WallLook((uid, sprite)))
                Redraw((uid, painted));
        }
    }

    #region Floors and walls

    private void OnPaintedShutdown(Entity<VgPaintedComponent> ent, ref ComponentShutdown args)
    {
        _drawnOn.Remove(ent);
        if (TryComp<SpriteComponent>(ent, out var sprite))
            ClearLayers((ent, sprite));
    }

    private void ClearLayers(Entity<SpriteComponent> ent)
    {
        for (var i = 0; _sprite.LayerMapTryGet(ent.AsNullable(), LayerPrefix + i, out var index, false); i++)
        {
            _sprite.RemoveLayer(ent.AsNullable(), index);
            _sprite.LayerMapRemove(ent.AsNullable(), LayerPrefix + i);
        }
    }

    /// <summary>
    ///     vg13 get_paint_state(): the paint.rsi state for the tile a coat is on.
    /// </summary>
    private string? FloorLook(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            !_proto.TryIndex<VgPaintLooksPrototype>("Default", out var looks))
        {
            return null;
        }

        var tile = _map.GetTileRef((gridUid, grid), xform.Coordinates);
        if (tile.Tile.IsEmpty)
            return null;

        var def = (ContentTileDefinition) IoCManager.Resolve<ITileDefinitionManager>()[tile.Tile.TypeId];
        // The tile, else the tile it's a kind of.
        string? id = def.ID;
        while (id != null)
        {
            if (looks.Floors.TryGetValue(id, out var look))
                return "f-" + look;
            id = _proto.TryIndex<ContentTileDefinition>(id, out var proto) && proto.Parents is { Length: > 0 } parents
                ? parents[0]
                : null;
        }

        return "f-" + looks.DefaultFloor;
    }

    private string? WallLook(Entity<SpriteComponent> ent)
    {
        if (!_proto.TryIndex<VgPaintLooksPrototype>("Default", out var looks))
            return null;

        var index = _sprite.LayerMapTryGet(ent.AsNullable(), WallLayer, out var junction, false) ? junction : 0;
        if (!_sprite.TryGetLayer(ent.AsNullable(), index, out _, false) || _sprite.LayerGetRsiState(ent.AsNullable(), index).Name is not { } state)
            return null;

        return looks.Walls.TryGetValue(state, out var look) ? "w-" + look : null;
    }

    private void Redraw(Entity<VgPaintedComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        ClearLayers(spriteEnt);
        var terrain = ent.Comp.Floor ? FloorLook(ent) : WallLook(spriteEnt);
        _drawnOn[ent] = terrain;
        if (terrain == null)
            return;

        for (var i = 0; i < ent.Comp.Layers.Count; i++)
        {
            var layer = ent.Comp.Layers[i];
            int index;
            if (layer.Mask == null)
            {
                index = _sprite.AddRsiLayer(spriteEnt, new RSI.StateId(terrain), PaintRsi);
            }
            else
            {
                if (Stroke(terrain, layer.Mask, layer.Dir) is not { } texture)
                    continue;
                index = _sprite.AddTextureLayer(spriteEnt, texture);
            }

            _sprite.LayerSetColor(spriteEnt, index, layer.Color);
            _sprite.LayerMapSet(spriteEnt, LayerPrefix + i, index);
        }
    }

    /// <summary>
    ///     A stroke's picture: the mask facing <paramref name="dir"/>, the terrain drawn over it where the mask is.
    /// </summary>
    private Texture? Stroke(string terrain, string mask, Direction dir)
    {
        var key = (terrain, mask, dir);
        if (_strokes.TryGetValue(key, out var cached))
            return cached;

        Texture? texture = null;
        if (Load(terrain) is { } ground && Load("mask-" + mask) is { } shape)
        {
            // RSI directions run south, north, east, west; the splatter has only one.
            var column = shape.Width >= 128
                ? dir switch { Direction.North => 1, Direction.East => 2, Direction.West => 3, _ => 0 }
                : 0;
            using var image = new Image<Rgba32>(32, 32);
            var dst = image.GetPixelSpan();
            var src = shape.GetPixelSpan();
            var under = ground.GetPixelSpan();
            for (var y = 0; y < 32; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var m = src[y * shape.Width + column * 32 + x];
                    if (m.A == 0)
                        continue;
                    var t = under[y * ground.Width + x];
                    var f = t.A / 255f;
                    dst[y * 32 + x] = new Rgba32(
                        (byte) MathF.Round(t.R * f + m.R * (1 - f)),
                        (byte) MathF.Round(t.G * f + m.G * (1 - f)),
                        (byte) MathF.Round(t.B * f + m.B * (1 - f)),
                        m.A);
                }
            }

            texture = _clyde.LoadTextureFromImage(image, $"vg paint {terrain} {mask} {dir}");
        }

        _strokes[key] = texture;
        return texture;
    }

    private Image<Rgba32>? Load(string state)
    {
        if (_images.TryGetValue(state, out var cached))
            return cached;

        Image<Rgba32>? image = null;
        if (_resources.TryContentFileRead(PaintRsi / $"{state}.png", out var stream))
        {
            using (stream)
            {
                image = Image.Load<Rgba32>(stream);
            }
        }

        _images[state] = image;
        return image;
    }

    #endregion

    #region Brushes and rollers

    private void OnToolState(Entity<VgPaintToolComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateTool(ent);
        _item.VisualsChanged(ent);
    }

    /// <summary>
    ///     vg13 painting_brush/paint_roller update_icon(): the paint on the bristles or the roller, and the brush's glint.
    /// </summary>
    private void UpdateTool(Entity<VgPaintToolComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        var painted = ent.Comp.Color is { } color;
        if (_sprite.LayerMapTryGet(spriteEnt, VgPaintToolLayers.Paint, out var paint, false))
        {
            _sprite.LayerSetVisible(spriteEnt, paint, painted);
            if (ent.Comp.Color is { } c)
                _sprite.LayerSetColor(spriteEnt, paint, c);
        }

        if (_sprite.LayerMapTryGet(spriteEnt, VgPaintToolLayers.Glint, out var glint, false))
            _sprite.LayerSetVisible(spriteEnt, glint, painted);
    }

    private void OnToolInhand(Entity<VgPaintToolComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (ent.Comp.Color is not { } color || !TryComp<ItemComponent>(ent, out var item) || item.RsiPath == null)
            return;

        var state = $"{ent.Comp.InhandOverlay}-inhand-{args.Location.ToString().ToLowerInvariant()}";
        args.Layers.Add(($"vgpaint-{state}", new PrototypeLayerData { RsiPath = item.RsiPath, State = state, Color = color }));
    }

    #endregion

    #region Buckets

    private void OnBucketState(Entity<VgPaintBucketComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateBucket(ent);
        _item.VisualsChanged(ent);
    }

    /// <summary>
    ///     vg13 metal_bucket/update_icon(): the splotches, the pigment rim and what's inside.
    /// </summary>
    private void UpdateBucket(Entity<VgPaintBucketComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        for (var i = 0; _sprite.LayerMapTryGet(spriteEnt, "vgspot-" + i, out var old, false); i++)
        {
            _sprite.RemoveLayer(spriteEnt, old);
            _sprite.LayerMapRemove(spriteEnt, "vgspot-" + i);
        }

        // Splotches go right over the bucket, under the rim and the paint inside.
        var at = _sprite.LayerMapTryGet(spriteEnt, VgPaintBucketLayers.Pigments, out var pigmentsIndex, false) ? pigmentsIndex : 1;
        for (var i = 0; i < ent.Comp.Spots.Count; i++)
        {
            var spot = ent.Comp.Spots[i];
            var index = _sprite.AddLayer(spriteEnt, new PrototypeLayerData { State = $"paint_spots{spot.State}", Color = spot.Color }, at + i);
            _sprite.LayerMapSet(spriteEnt, "vgspot-" + i, index);
        }

        if (_sprite.LayerMapTryGet(spriteEnt, VgPaintBucketLayers.Pigments, out var pigments, false))
        {
            _sprite.LayerSetVisible(spriteEnt, pigments, ent.Comp.Pigments != null);
            if (ent.Comp.Pigments is { } p)
                _sprite.LayerSetColor(spriteEnt, pigments, p);
        }

        if (_sprite.LayerMapTryGet(spriteEnt, VgPaintBucketLayers.Inside, out var inside, false))
        {
            _sprite.LayerSetVisible(spriteEnt, inside, ent.Comp.Inside != null);
            if (ent.Comp.Inside is { } c)
                _sprite.LayerSetColor(spriteEnt, inside, c);
        }
    }

    private void OnBucketInhand(Entity<VgPaintBucketComponent> ent, ref GetInhandVisualsEvent args)
    {
        if (ent.Comp.Pigments is not { } color || !TryComp<ItemComponent>(ent, out var item) || item.RsiPath == null)
            return;

        var state = $"paint_pigments-inhand-{args.Location.ToString().ToLowerInvariant()}";
        args.Layers.Add(("vgpaint-pigments", new PrototypeLayerData { RsiPath = item.RsiPath, State = state, Color = color }));
    }

    private void OnBucketWorn(Entity<VgPaintBucketComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (args.Slot != "head" || ent.Comp.Pigments is not { } color ||
            !TryComp<Content.Shared.Clothing.Components.ClothingComponent>(ent, out var clothing) || clothing.RsiPath == null)
        {
            return;
        }

        args.Layers.Add(("vgpaint-pigments", new PrototypeLayerData
        {
            RsiPath = clothing.RsiPath,
            State = "paint_pigments-equipped-HELMET",
            Color = color,
        }));
    }

    #endregion
}
