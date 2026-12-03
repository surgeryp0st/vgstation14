using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;

namespace Content.Client._VG.View;

/// <summary>
///     Blacks out the tiles the local mob can't see (<see cref="VgViewSystem"/>), over everything drawn in the world.
/// </summary>
/// <remarks>
///     Sight spreads outwards from the mob's tile, one ring of tiles at a time: a tile is seen if the tile next to it
///     on the way back to the mob is seen and not opaque (for a tile off the straight and diagonal lines, either of
///     the two tiles that way will do). Opaque tiles are seen themselves but hide what's behind them, and a diagonal
///     gap between two opaque tiles can't be seen through. Looking through a doorway this shows BYOND's widening
///     cone of tiles.
/// </remarks>
public sealed class VgViewOverlay : Overlay
{
    private readonly IEntityManager _entMan;
    private readonly VgViewSystem _view;
    private readonly SharedTransformSystem _transform;

    /// <summary>
    ///     Never work further out than this many tiles (a very zoomed-out view just stays black past it).
    /// </summary>
    private const int MaxRange = 48;

    private bool[] _seen = Array.Empty<bool>();
    private sbyte[] _opaque = Array.Empty<sbyte>();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public VgViewOverlay(IEntityManager entMan, VgViewSystem view)
    {
        _entMan = entMan;
        _view = view;
        _transform = entMan.System<SharedTransformSystem>();
        ZIndex = 100;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_view.Active || !_view.TryGetOrigin(out var grid, out var origin))
            return;

        var gridMatrix = _transform.GetWorldMatrix(grid.Owner);
        if (!Matrix3x2.Invert(gridMatrix, out var invGrid))
            return;

        var tileSize = grid.Comp.TileSize;
        var local = invGrid.TransformBox(args.WorldBounds);
        var minX = (int) MathF.Floor(local.Left / tileSize);
        var minY = (int) MathF.Floor(local.Bottom / tileSize);
        var maxX = (int) MathF.Floor(local.Right / tileSize);
        var maxY = (int) MathF.Floor(local.Top / tileSize);

        var range = Math.Max(Math.Max(Math.Abs(minX - origin.X), Math.Abs(maxX - origin.X)),
            Math.Max(Math.Abs(minY - origin.Y), Math.Abs(maxY - origin.Y)));
        range = Math.Min(range, MaxRange);

        Compute(grid, origin, range);

        var handle = args.WorldHandle;
        handle.SetTransform(gridMatrix);
        // A hair of overlap so neighbouring black tiles don't show seams when zoomed.
        const float pad = 0.01f;
        var size = range * 2 + 1;
        for (var x = minX; x <= maxX; x++)
        {
            for (var y = minY; y <= maxY; y++)
            {
                var dx = x - origin.X;
                var dy = y - origin.Y;
                if (Math.Abs(dx) <= range && Math.Abs(dy) <= range && _seen[(dx + range) * size + dy + range])
                    continue;

                handle.DrawRect(new Box2(x * tileSize - pad, y * tileSize - pad,
                    (x + 1) * tileSize + pad, (y + 1) * tileSize + pad), Color.Black);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private void Compute(Entity<MapGridComponent> grid, Vector2i origin, int range)
    {
        var size = range * 2 + 1;
        if (_seen.Length < size * size)
        {
            _seen = new bool[size * size];
            _opaque = new sbyte[size * size];
        }

        Array.Clear(_seen, 0, size * size);
        Array.Clear(_opaque, 0, size * size);
        var occluders = _entMan.GetEntityQuery<OccluderComponent>();

        int Index(int dx, int dy) => (dx + range) * size + dy + range;

        bool Clear(int dx, int dy)
        {
            if (dx == 0 && dy == 0)
                return true;

            var i = Index(dx, dy);
            if (_opaque[i] == 0)
                _opaque[i] = (sbyte) (_view.Opaque(grid, origin + new Vector2i(dx, dy), occluders) ? 2 : 1);
            return _opaque[i] == 1;
        }

        bool SeesPast(int dx, int dy) => _seen[Index(dx, dy)] && Clear(dx, dy);

        _seen[Index(0, 0)] = true;
        for (var d = 1; d <= range; d++)
        {
            for (var dx = -d; dx <= d; dx++)
            {
                for (var dy = -d; dy <= d; dy++)
                {
                    if (Math.Abs(dx) != d && Math.Abs(dy) != d)
                        continue;

                    var sx = Math.Sign(dx);
                    var sy = Math.Sign(dy);
                    var ax = Math.Abs(dx);
                    var ay = Math.Abs(dy);
                    bool seen;
                    if (ax == ay)
                    {
                        // Diagonal: through the diagonal tile, unless both tiles beside the gap are opaque.
                        seen = SeesPast(dx - sx, dy - sy) && (Clear(dx - sx, dy) || Clear(dx, dy - sy));
                    }
                    else if (ax > ay)
                    {
                        seen = SeesPast(dx - sx, dy) || dy != 0 && SeesPast(dx - sx, dy - sy);
                    }
                    else
                    {
                        seen = SeesPast(dx, dy - sy) || dx != 0 && SeesPast(dx - sx, dy - sy);
                    }

                    _seen[Index(dx, dy)] = seen;
                }
            }
        }
    }
}
