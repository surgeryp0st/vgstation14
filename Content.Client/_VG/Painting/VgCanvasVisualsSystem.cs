using System.Numerics;
using Content.Client.Items.Systems;
using Content.Shared._VG.Painting;
using Content.Shared.Hands;
using Content.Shared.Item;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using Color = Robust.Shared.Maths.Color;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VG.Painting;

/// <summary>
///     Draws vg13 custom paintings: a hung canvas's bitmap on its blank (render_on()), what glows unshaded over it
///     (render_nanomap()), its frame and the easel's holder; the easel's rest under the canvas; the colours on a palette.
/// </summary>
public sealed class VgCanvasVisualsSystem : EntitySystem
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private ItemSystem _item = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly ResPath ItemsRsi = new("/Textures/_VG/obj/painting_items.rsi");
    private const float Pixel = 1f / 32f;

    private readonly Dictionary<EntityUid, (OwnedTexture? Paint, OwnedTexture? Glow)> _textures = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgCanvasComponent, ComponentStartup>((uid, comp, _) => UpdateCanvas((uid, comp)));
        SubscribeLocalEvent<VgCanvasComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateCanvas((uid, comp)));
        SubscribeLocalEvent<VgCanvasComponent, ComponentShutdown>(OnCanvasShutdown);

        SubscribeLocalEvent<VgEaselComponent, AfterAutoHandleStateEvent>((uid, comp, _) => UpdateEasel((uid, comp)));
        SubscribeLocalEvent<VgEaselComponent, ComponentStartup>((uid, comp, _) => UpdateEasel((uid, comp)));

        SubscribeLocalEvent<VgPaletteComponent, AfterAutoHandleStateEvent>(OnPaletteState);
        SubscribeLocalEvent<VgPaletteComponent, ComponentStartup>((uid, comp, _) => UpdatePalette((uid, comp)));
        SubscribeLocalEvent<VgPaletteComponent, GetInhandVisualsEvent>(OnPaletteInhand, after: [typeof(ItemSystem)]);
    }

    #region Canvas

    private void OnCanvasShutdown(Entity<VgCanvasComponent> ent, ref ComponentShutdown args)
    {
        if (_textures.Remove(ent, out var old))
        {
            old.Paint?.Dispose();
            old.Glow?.Dispose();
        }
    }

    private void UpdateCanvas(Entity<VgCanvasComponent> ent)
    {
        var canvas = ent.Comp;
        if (!canvas.Hung || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        _sprite.SetOffset(spriteEnt, canvas.HangOffset);
        if (_sprite.LayerMapTryGet(spriteEnt, "base", out var baseLayer, false))
            _sprite.LayerSetRsiState(spriteEnt, baseLayer, canvas.Base);

        // The bitmap, at its place on the blank: columns from OffsetX, rows up from OffsetY.
        var paint = MakeTexture(canvas, canvas.Bitmap, false);
        var glow = VgCanvas.Glows(canvas) ? MakeTexture(canvas, canvas.Nanomap, true) : null;
        if (_textures.Remove(ent, out var old))
        {
            old.Paint?.Dispose();
            old.Glow?.Dispose();
        }

        _textures[ent] = (paint, glow);
        var offset = new Vector2(canvas.OffsetX + canvas.Width / 2f - 16, canvas.OffsetY + canvas.Height / 2f - 16) * Pixel;
        SetTextureLayer(spriteEnt, "paint", paint, offset, false);
        SetTextureLayer(spriteEnt, "glow", glow, offset, true);

        var frame = EnsureLayer(spriteEnt, "frame");
        _sprite.LayerSetRsi(spriteEnt, frame, ItemsRsi, canvas.Frame);
        _sprite.LayerSetVisible(spriteEnt, frame, canvas.Framed);

        // vg13 easel update_icon(): the holder sits on the canvas's top edge, drawn over it.
        var holder = EnsureLayer(spriteEnt, "holder");
        _sprite.LayerSetRsi(spriteEnt, holder, ItemsRsi, "easel_holder");
        _sprite.LayerSetOffset(spriteEnt, holder, new Vector2(0, canvas.OffsetY + canvas.Height) * Pixel);
        _sprite.LayerSetVisible(spriteEnt, holder, canvas.Easel != null);

        if (canvas.Easel is { } easel && TryComp<VgEaselComponent>(easel, out var easelComp))
            UpdateEasel((easel, easelComp));
    }

    private int EnsureLayer(Entity<SpriteComponent> sprite, string key)
    {
        if (_sprite.LayerMapTryGet(sprite.AsNullable(), key, out var layer, false))
            return layer;

        layer = _sprite.AddTextureLayer(sprite.AsNullable(), (Texture?) null);
        _sprite.LayerMapSet(sprite.AsNullable(), key, layer);
        return layer;
    }

    private void SetTextureLayer(Entity<SpriteComponent> sprite, string key, Texture? texture, Vector2 offset, bool unshaded)
    {
        var layer = EnsureLayer(sprite, key);
        if (texture == null)
        {
            _sprite.LayerSetVisible(sprite.AsNullable(), layer, false);
            return;
        }

        _sprite.LayerSetTexture(sprite.AsNullable(), layer, texture);
        _sprite.LayerSetOffset(sprite.AsNullable(), layer, offset);
        _sprite.LayerSetVisible(sprite.AsNullable(), layer, true);
        if (unshaded)
            sprite.Comp.LayerSetShader(layer, "unshaded");
    }

    /// <summary>The canvas's pixels as a texture; black glows nothing, so it's left out of the nanomap.</summary>
    private OwnedTexture? MakeTexture(VgCanvasComponent canvas, List<Color> pixels, bool glow)
    {
        if (canvas.Width <= 0 || canvas.Height <= 0 || pixels.Count != canvas.Width * canvas.Height)
            return null;

        var image = new Image<Rgba32>(canvas.Width, canvas.Height);
        var span = image.GetPixelSpan();
        for (var i = 0; i < pixels.Count; i++)
        {
            var c = pixels[i];
            span[i] = glow && VgCanvas.SameRgb(c, Color.Black)
                ? new Rgba32(0, 0, 0, 0)
                : new Rgba32(c.RByte, c.GByte, c.BByte, c.AByte);
        }

        return _clyde.LoadTextureFromImage(image, $"vgcanvas-{(glow ? "glow" : "paint")}");
    }

    #endregion

    /// <summary>vg13 easel update_icon(): the rest under the canvas; its holder is drawn by the canvas.</summary>
    private void UpdateEasel(Entity<VgEaselComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        var canvas = CompOrNull<VgCanvasComponent>(ent.Comp.Canvas);
        var restY = (canvas?.OffsetY ?? ent.Comp.RestY) - ent.Comp.RestHeight;
        if (_sprite.LayerMapTryGet(spriteEnt, "rest", out var rest, false))
            _sprite.LayerSetOffset(spriteEnt, rest, new Vector2(0, restY) * Pixel);
        if (_sprite.LayerMapTryGet(spriteEnt, "holder", out var holder, false))
            _sprite.LayerSetVisible(spriteEnt, holder, canvas == null);
    }

    #region Palette

    private void OnPaletteState(Entity<VgPaletteComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdatePalette(ent);
        _item.VisualsChanged(ent);
        if (_ui.TryGetOpenUi<VgPaletteBoundUserInterface>(ent.Owner, VgPaletteUiKey.Key, out var bui))
            bui.Refresh();
    }

    /// <summary>vg13 palette update_icon(): a dab of each colour, twelve places round the palette.</summary>
    private void UpdatePalette(Entity<VgPaletteComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        for (var i = 0; _sprite.LayerMapTryGet(spriteEnt, "vgpalette-" + i, out var old, false); i++)
        {
            _sprite.RemoveLayer(spriteEnt, old);
            _sprite.LayerMapRemove(spriteEnt, "vgpalette-" + i);
        }

        for (var i = 0; i < ent.Comp.Colors.Count; i++)
        {
            var layer = _sprite.AddRsiLayer(spriteEnt, new RSI.StateId($"palette-color{i % 12 + 1}"), ItemsRsi);
            _sprite.LayerSetColor(spriteEnt, layer, ent.Comp.Colors[i].Color);
            _sprite.LayerMapSet(spriteEnt, "vgpalette-" + i, layer);
        }
    }

    private void OnPaletteInhand(Entity<VgPaletteComponent> ent, ref GetInhandVisualsEvent args)
    {
        var hand = args.Location.ToString().ToLowerInvariant();
        for (var i = 0; i < ent.Comp.Colors.Count; i++)
        {
            var state = $"palette-color{i % 4 + 1}-inhand-{hand}";
            args.Layers.Add(($"vgpalette-{i}-{hand}", new PrototypeLayerData
            {
                RsiPath = ItemsRsi.ToString(),
                State = state,
                Color = ent.Comp.Colors[i].Color,
            }));
        }
    }

    #endregion
}
