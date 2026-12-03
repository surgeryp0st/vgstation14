using Content.Shared._VG.Tables;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Tables;

/// <summary>
///     vg13's table icon selection, done where the icons are drawn. A table looks at the tables on the eight tiles
///     around it and picks one of the type's icon states and a direction.
/// </summary>
public sealed class VgTableIconSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    // BYOND dirs: 1 north, 2 south, 4 east, 8 west; diagonals are their sums.
    private static readonly int[] AllDirs = [1, 2, 4, 8, 5, 6, 9, 10];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgTableIconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgTableIconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<VgTableIconComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<VgTableIconComponent> ent, ref ComponentStartup args)
    {
        UpdateAround(ent, Transform(ent), includeSelf: true);
    }

    private void OnAnchorChanged(Entity<VgTableIconComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateAround(ent, args.Transform, includeSelf: true);
    }

    private void OnShutdown(Entity<VgTableIconComponent> ent, ref ComponentShutdown args)
    {
        UpdateAround(ent, Transform(ent), includeSelf: false);
    }

    /// <summary>
    ///     vg13 update_adjacent().
    /// </summary>
    private void UpdateAround(EntityUid uid, TransformComponent xform, bool includeSelf)
    {
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var grid2 = (gridUid, grid);
        var tile = _map.TileIndicesFor(grid2, xform.Coordinates);
        if (includeSelf)
            UpdateIcon(uid, grid2, tile);

        foreach (var dir in AllDirs)
        {
            var other = Table(grid2, tile + Step(dir), except: uid);
            if (other != null)
                UpdateIcon(other.Value, grid2, tile + Step(dir), ignore: includeSelf ? null : uid);
        }
    }

    private void UpdateIcon(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile, EntityUid? ignore = null)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || !TryComp<VgTableIconComponent>(uid, out var table))
            return;

        if (!Transform(uid).Anchored)
        {
            SetIcon((uid, sprite), table.Base, 2);
            return;
        }

        var dirSum = 0;
        foreach (var direction in AllDirs)
        {
            // So smooth tables don't go smooth through windows, on this tile or the other one.
            if (HasWindow(grid, tile, direction) || HasWindow(grid, tile + Step(direction), Inverse(direction)))
                continue;

            var other = Table(grid, tile + Step(direction), except: ignore);
            if (other == null || other == uid)
                continue;

            dirSum += direction switch
            {
                1 or 2 or 4 or 8 => direction,
                5 => 16,
                6 => 32,
                10 => 64,
                9 => 128,
                _ => 0,
            };
        }

        var type = 0; // stand-alone
        if (IsCardinal(dirSum % 16))
        {
            type = 1; // end table
            dirSum %= 16;
        }

        if (dirSum % 16 is 3 or 12)
        {
            type = 2; // one tile thick, straight
            dirSum = dirSum % 16 == 3 ? 2 : 4;
        }

        if (dirSum % 16 is 5 or 6 or 9 or 10)
        {
            // A full corner if the diagonal between the two is a table too; otherwise a one-tile-thick corner.
            type = Table(grid, tile + Step(dirSum % 16), except: ignore) != null ? 3 : 2;
            dirSum %= 16;
        }

        if (dirSum % 16 is 13 or 14 or 7 or 11)
        {
            // Three-way intersections.
            type = 5;
            switch (dirSum % 16)
            {
                case 7:
                    (dirSum, type) = dirSum switch
                    {
                        23 => (8, 6),
                        39 => (4, 6),
                        55 or 119 or 247 or 183 => (4, 3),
                        _ => (4, type),
                    };
                    break;
                case 11:
                    (dirSum, type) = dirSum switch
                    {
                        75 => (5, 6),
                        139 => (9, 6),
                        203 or 219 or 251 or 235 => (8, 3),
                        _ => (8, type),
                    };
                    break;
                case 13:
                    (dirSum, type) = dirSum switch
                    {
                        29 => (10, 6),
                        141 => (6, 6),
                        189 or 221 or 253 or 157 => (1, 3),
                        _ => (1, type),
                    };
                    break;
                case 14:
                    (dirSum, type) = dirSum switch
                    {
                        46 => (1, 6),
                        78 => (2, 6),
                        110 or 254 or 238 or 126 => (2, 3),
                        _ => (2, type),
                    };
                    break;
            }
        }

        if (dirSum % 16 == 15)
            type = 4; // four-way: the middle icon

        var state = type switch
        {
            1 => $"{table.Base}_1tileendtable",
            2 => $"{table.Base}_1tilethick",
            3 => $"{table.Base}_dir",
            4 => $"{table.Base}_middle",
            5 => $"{table.Base}_dir2",
            6 => $"{table.Base}_dir3",
            _ => table.Base,
        };
        SetIcon((uid, sprite), state, Array.IndexOf(AllDirs, dirSum) >= 0 ? dirSum : 2);
    }

    private void SetIcon(Entity<SpriteComponent> sprite, string state, int byondDir)
    {
        _sprite.LayerSetRsiState(sprite.AsNullable(), 0, state);
        sprite.Comp.EnableDirectionOverride = true;
        sprite.Comp.DirectionOverride = ToDirection(byondDir);
    }

    private EntityUid? Table(Entity<MapGridComponent> grid, Vector2i tile, EntityUid? except)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (ent != except && HasComp<VgTableIconComponent>(ent.Value))
                return ent.Value;
        }

        return null;
    }

    /// <summary>
    ///     A directional window on <paramref name="tile"/> on its <paramref name="byondDir"/> side.
    /// </summary>
    private bool HasWindow(Entity<MapGridComponent> grid, Vector2i tile, int byondDir)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (!HasComp<WallMountComponent>(ent.Value) || !_tag.HasTag(ent.Value, WindowTag))
                continue;

            if (ToByond(Transform(ent.Value).LocalRotation.GetCardinalDir()) == byondDir)
                return true;
        }

        return false;
    }

    private static bool IsCardinal(int dir) => dir is 1 or 2 or 4 or 8;

    private static int Inverse(int dir) => dir switch
    {
        1 => 2, 2 => 1, 4 => 8, 8 => 4, 5 => 10, 6 => 9, 9 => 6, 10 => 5, _ => 0,
    };

    private static Vector2i Step(int dir)
    {
        var x = (dir & 4) != 0 ? 1 : (dir & 8) != 0 ? -1 : 0;
        var y = (dir & 1) != 0 ? 1 : (dir & 2) != 0 ? -1 : 0;
        return new Vector2i(x, y);
    }

    private static Direction ToDirection(int dir) => dir switch
    {
        1 => Direction.North,
        2 => Direction.South,
        4 => Direction.East,
        8 => Direction.West,
        5 => Direction.NorthEast,
        6 => Direction.SouthEast,
        9 => Direction.NorthWest,
        10 => Direction.SouthWest,
        _ => Direction.South,
    };

    private static int ToByond(Direction dir) => dir switch
    {
        Direction.North => 1,
        Direction.South => 2,
        Direction.East => 4,
        Direction.West => 8,
        _ => 0,
    };
}
