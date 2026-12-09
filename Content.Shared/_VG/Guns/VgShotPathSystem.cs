using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._VG.Guns;

/// <summary>
///     The tiles a vg13 shot passes through. vg13 projectiles don't fly a straight line: bresenham_step() moves them a
///     tile across or along at a time, so a diagonal shot climbs a staircase, and a shot only meets what is on its
///     own tiles. A straight 45° line runs exactly through tile corners, so a ray was stopped by any wall touching a
///     corner of it (standing by a wall and shooting diagonally past it hit the wall). vg13 bullets fly the path
///     itself (<c>VgBulletSystem</c>); rays (hitscan lasers) still go straight but meet only what stands on it.
/// </summary>
public sealed class VgShotPathSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    ///     How many tiles of vg13's path are worked out. vg13 projectiles die after 50 steps (kill_count).
    /// </summary>
    public const int Steps = 64;

    /// <summary>
    ///     vg13's path for a shot from a point in a direction (process_step() and bresenham_step()).
    /// </summary>
    public VgShotPath? Make(MapCoordinates from, Vector2 direction)
    {
        if (from.MapId == MapId.Nullspace || direction.LengthSquared() < 0.000001f)
            return null;

        var path = new VgShotPath { Map = from.MapId };
        if (_maps.TryFindGridAt(from, out var gridUid, out var grid))
        {
            path.Grid = gridUid;
            path.Start = _maps.TileIndicesFor(gridUid, grid, from);
            // The grid's own frame: a rotated grid turns the shot with it.
            direction = (-_transform.GetWorldRotation(gridUid)).RotateVec(direction);
        }
        else
        {
            path.Start = new Vector2i((int) MathF.Floor(from.Position.X), (int) MathF.Floor(from.Position.Y));
        }

        var steps = VgBresenham.Toward(direction);
        var tile = path.Start;
        path.Tiles.Add(tile);
        for (var i = 0; i < Steps; i++)
        {
            steps.Step(ref tile);
            path.Tiles.Add(tile);
        }

        var end = tile - path.Start;
        path.Reach = Math.Max(Math.Abs(end.X), Math.Abs(end.Y));
        return path;
    }

    /// <summary>
    ///     Whether a shot on this path can meet a thing: it stands on one of the path's tiles, or somewhere the path
    ///     doesn't say (another grid, past its end).
    /// </summary>
    public bool Meets(VgShotPath path, EntityUid other)
    {
        if (HasComp<MapGridComponent>(other) || !TryComp<TransformComponent>(other, out var xform))
            return true;

        Vector2i tile;
        if (path.Grid is { } gridUid)
        {
            if (xform.GridUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
                return true;

            tile = _maps.TileIndicesFor(gridUid, grid, xform.Coordinates);
        }
        else
        {
            if (xform.GridUid != null || xform.MapID != path.Map)
                return true;

            var pos = _transform.GetWorldPosition(xform);
            tile = new Vector2i((int) MathF.Floor(pos.X), (int) MathF.Floor(pos.Y));
        }

        var offset = tile - path.Start;
        if (Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) > path.Reach)
            return true;

        return path.Tiles.Contains(tile);
    }
}

/// <summary>
///     vg13's tiles for one shot (<see cref="VgShotPathSystem"/>).
/// </summary>
public sealed class VgShotPath
{
    /// <summary>The grid whose tiles these are; null for the map's own one-metre tiles off any grid.</summary>
    public EntityUid? Grid;

    public MapId Map;

    public Vector2i Start;

    /// <summary>How far (in tiles, the larger axis) the worked-out path goes.</summary>
    public int Reach;

    public readonly HashSet<Vector2i> Tiles = new();
}

/// <summary>
///     vg13's bresenham_step(): a shot's way from tile to tile. Each step goes one tile along the longer axis (dA), or,
///     when the error runs out, one along the other (dB), which vg13 takes in the same moment as the next.
/// </summary>
public struct VgBresenham
{
    /// <summary>
    ///     A direction is scaled to whole tiles by this (divisible by every distance up to 10 tiles), so the path toward
    ///     a clicked tile is exactly vg13's.
    /// </summary>
    private const float Scale = 2520f;

    public Vector2i StepA;
    public Vector2i StepB;
    public float DistA;
    public float DistB;
    public float Error;

    /// <summary>vg13 OnFired(): dist_x, dist_y, dx, dy and error for a shot in this direction.</summary>
    public static VgBresenham Toward(Vector2 direction)
    {
        var scaled = direction * (Scale / MathF.Max(MathF.Abs(direction.X), MathF.Abs(direction.Y)));
        var distX = MathF.Round(MathF.Abs(scaled.X));
        var distY = MathF.Round(MathF.Abs(scaled.Y));
        var stepX = new Vector2i(scaled.X > 0 ? 1 : -1, 0);
        var stepY = new Vector2i(0, scaled.Y > 0 ? 1 : -1);

        return distX > distY
            ? new VgBresenham { DistA = distX, DistB = distY, StepA = stepX, StepB = stepY, Error = distX / 2 - distY }
            : new VgBresenham { DistA = distY, DistB = distX, StepA = stepY, StepB = stepX, Error = distY / 2 - distX };
    }

    /// <summary>
    ///     One step from <paramref name="tile"/>. True if it went along the longer axis, the step vg13 waits
    ///     projectile_speed after.
    /// </summary>
    public bool Step(ref Vector2i tile)
    {
        if (Error < 0)
        {
            tile += StepB;
            Error += DistA;
            return false;
        }

        tile += StepA;
        Error -= DistB;
        return true;
    }
}
