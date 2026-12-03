using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._VG.View;

/// <summary>
///     Blacks out the tiles the local mob can't see (<see cref="VgViewSystem"/>), over everything drawn in the world.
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
                if (_view.SeenTile(new Vector2i(x, y)))
                    continue;

                handle.DrawRect(new Box2(x * tileSize - pad, y * tileSize - pad,
                    (x + 1) * tileSize + pad, (y + 1) * tileSize + pad), Color.Black);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
