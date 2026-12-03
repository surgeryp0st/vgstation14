using Robust.Client.Utility;
using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._VG.Chat;

/// <summary>
///     A chat icon (<see cref="VgIconTag"/>): the sprite's south-facing look, cropped to its visible pixels and scaled to
///     fill the icon, so a pill drawn in a corner of its 32-pixel frame isn't a speck.
/// </summary>
public sealed class VgIconView : EntityPrototypeView
{
    /// <summary>Visible pixel bounds of a state's first south frame, in frame pixels, by RSI path and state.</summary>
    private static readonly Dictionary<(ResPath, string), Box2i?> Bounds = new();

    private readonly IEntityManager _entMan;
    private readonly IResourceManager _resources;

    public VgIconView(IEntityManager entMan, IResourceManager resources) : base()
    {
        _entMan = entMan;
        _resources = resources;
        Stretch = StretchMode.Fit;
        OverrideDirection = Direction.South;
    }

    protected override void Draw(IRenderHandle renderHandle)
    {
        if (Entity is not { } ent || !_entMan.EntityExists(ent) || VisibleBounds(ent.Comp1) is not { } bounds)
        {
            base.Draw(renderHandle);
            return;
        }

        var sprite = ent.Comp1;
        var frame = Frame(sprite);

        // Fill the control with the visible part, keeping whole-pixel steps where the sprite is small.
        var size = new Vector2(bounds.Width, bounds.Height);
        var scale = MathF.Min(PixelSize.X / size.X, PixelSize.Y / size.Y);
        if (scale > 1)
            scale = MathF.Floor(scale);

        // Sprite pixels are drawn around the frame's centre (plus the sprite's offset); put the visible part's centre
        // at the control's.
        var center = new Vector2(bounds.Left + bounds.Width / 2f, bounds.Top + bounds.Height / 2f) - frame / 2f;
        var offset = sprite.Offset * new Vector2(1, -1) * EyeManager.PixelsPerMeter;
        var position = PixelSize / 2f - (center + offset) * scale;

        var world = renderHandle.DrawingHandleWorld;
        var oldModulate = world.Modulate;
        world.Modulate *= Modulate * ActualModulateSelf;
        renderHandle.DrawEntity(ent, position, new Vector2(scale), Angle.Zero, Angle.Zero, Direction.South, sprite, ent.Comp2,
            _entMan.System<SharedTransformSystem>());
        world.Modulate = oldModulate;
    }

    private static Vector2 Frame(SpriteComponent sprite)
    {
        foreach (var layer in sprite.AllLayers)
        {
            if (layer.Visible && layer.ActualRsi is { } rsi)
                return rsi.Size;
        }

        return new Vector2(EyeManager.PixelsPerMeter);
    }

    /// <summary>The union of the visible layers' visible pixels, or null to draw it whole.</summary>
    public Box2i? VisibleBounds(SpriteComponent sprite)
    {
        Box2i? union = null;
        foreach (var layer in sprite.AllLayers)
        {
            if (!layer.Visible)
                continue;

            // Layers drawn from a bare texture, offset or scaled: don't guess, draw the whole sprite.
            if (layer.ActualRsi is not { } rsi || layer is not SpriteComponent.Layer concrete ||
                concrete.Offset != Vector2.Zero || concrete.Scale != Vector2.One)
            {
                return null;
            }

            var state = layer.RsiState.Name;
            if (state == null)
                continue;

            if (StateBounds(rsi, state) is not { } bounds)
                continue;

            union = union is { } u ? u.Union(bounds) : bounds;
        }

        return union;
    }

    private Box2i? StateBounds(RSI rsi, string state)
    {
        var key = (rsi.Path, state);
        if (Bounds.TryGetValue(key, out var cached))
            return cached;

        Box2i? found = null;
        if (_resources.TryContentFileRead(rsi.Path / $"{state}.png", out var stream))
        {
            using (stream)
            using (var image = Image.Load<Rgba32>(stream))
            {
                // The first frame of the south direction is the top-left one.
                int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
                var width = Math.Min(rsi.Size.X, image.Width);
                var height = Math.Min(rsi.Size.Y, image.Height);
                // The sandbox doesn't allow the image indexer; the engine's pixel span is fine.
                var pixels = image.GetPixelSpan();
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        if (pixels[y * image.Width + x].A < 16)
                            continue;
                        minX = Math.Min(minX, x);
                        minY = Math.Min(minY, y);
                        maxX = Math.Max(maxX, x);
                        maxY = Math.Max(maxY, y);
                    }
                }

                if (maxX >= 0)
                    found = new Box2i(minX, minY, maxX + 1, maxY + 1);
            }
        }

        Bounds[key] = found;
        return found;
    }
}
