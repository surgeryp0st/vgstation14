using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._VG.View;

/// <summary>
///     Blacks out the tiles the local mob can't see (<see cref="VgViewSystem"/>), over everything drawn in the world;
///     partly, for tiles coming into or going out of view as the mob glides.
/// </summary>
public sealed class VgViewOverlay : Overlay
{
    private readonly VgViewSystem _view;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public VgViewOverlay(VgViewSystem view)
    {
        _view = view;
        ZIndex = 100;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_view.Active || args.MapId != _view.MapId || !Matrix3x2.Invert(_view.Frame, out var inv))
            return;

        var tileSize = _view.TileSize;
        var viewBox = args.Viewport.Eye is { } eye ? _view.CameraBox(eye) : _view.ViewBox;
        var local = inv.TransformBox(args.WorldBounds);
        var minX = (int) MathF.Floor(local.Left / tileSize);
        var minY = (int) MathF.Floor(local.Bottom / tileSize);
        var maxX = (int) MathF.Floor(local.Right / tileSize);
        var maxY = (int) MathF.Floor(local.Top / tileSize);

        var handle = args.WorldHandle;
        handle.SetTransform(_view.Frame);
        // A hair of overlap so neighbouring black tiles don't show seams when zoomed.
        const float pad = 0.01f;
        for (var x = minX; x <= maxX; x++)
        {
            for (var y = minY; y <= maxY; y++)
            {
                var darkness = _view.Darkness(new Vector2i(x, y));
                if (darkness <= 0)
                    continue;

                if (viewBox is { } clip && !clip.Intersects(new Box2(x * tileSize, y * tileSize, (x + 1) * tileSize, (y + 1) * tileSize)))
                    continue;

                handle.DrawRect(new Box2(x * tileSize - pad, y * tileSize - pad,
                    (x + 1) * tileSize + pad, (y + 1) * tileSize + pad), Color.Black.WithAlpha(darkness));
            }
        }

        // vg13's screen edge, gliding with the camera.
        if (viewBox is { } box)
        {
            var outer = new Box2(MathF.Min(local.Left, box.Left) - 1, MathF.Min(local.Bottom, box.Bottom) - 1,
                MathF.Max(local.Right, box.Right) + 1, MathF.Max(local.Top, box.Top) + 1);
            handle.DrawRect(new Box2(outer.Left, outer.Bottom, outer.Right, box.Bottom), Color.Black);
            handle.DrawRect(new Box2(outer.Left, box.Top, outer.Right, outer.Top), Color.Black);
            handle.DrawRect(new Box2(outer.Left, box.Bottom, box.Left, box.Top), Color.Black);
            handle.DrawRect(new Box2(box.Right, box.Bottom, outer.Right, box.Top), Color.Black);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
