using Content.Shared._VG.Windows;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._VG.Windows;

/// <summary>
///     vg13 /obj/structure/window/relativewall() for directional windows, done where the icons are drawn.
/// </summary>
public sealed class VgDirectionalWindowIconSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    // BYOND dirs.
    private const int North = 1, South = 2, East = 4, West = 8;
    private static readonly int[] Cardinals = [North, South, East, West];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDirectionalWindowIconComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgDirectionalWindowIconComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<VgDirectionalWindowIconComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<VgDirectionalWindowIconComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<VgDirectionalWindowIconComponent> ent, ref ComponentStartup args)
    {
        UpdateAround(ent, Transform(ent), null);
    }

    private void OnAnchorChanged(Entity<VgDirectionalWindowIconComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateAround(ent, args.Transform, null);
    }

    private void OnMove(Entity<VgDirectionalWindowIconComponent> ent, ref MoveEvent args)
    {
        if (args.NewRotation != args.OldRotation)
            UpdateAround(ent, args.Component, null);
    }

    private void OnShutdown(Entity<VgDirectionalWindowIconComponent> ent, ref ComponentShutdown args)
    {
        UpdateAround(ent, Transform(ent), ent);
    }

    /// <summary>
    ///     vg13 relativewall() + relativewall_neighbours(): this window, the windows on its tile and the four around.
    /// </summary>
    private void UpdateAround(EntityUid uid, TransformComponent xform, EntityUid? removed)
    {
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
        {
            if (removed == null)
                UpdateIcon(uid, default, default, null);
            return;
        }

        var grid = (gridUid, gridComp);
        var tile = _map.TileIndicesFor(grid, xform.Coordinates);
        if (removed == null)
            UpdateIcon(uid, grid, tile, null);

        UpdateTile(grid, tile, uid, removed);
        foreach (var dir in Cardinals)
            UpdateTile(grid, tile + Step(dir), uid, removed);
    }

    private void UpdateTile(Entity<MapGridComponent> grid, Vector2i tile, EntityUid except, EntityUid? removed)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (ent != except && HasComp<VgDirectionalWindowIconComponent>(ent.Value))
                UpdateIcon(ent.Value, grid, tile, removed);
        }
    }

    private void UpdateIcon(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile, EntityUid? removed)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite) || !TryComp<VgDirectionalWindowIconComponent>(uid, out var window))
            return;

        var xform = Transform(uid);
        if (!xform.Anchored || grid.Owner == EntityUid.Invalid)
        {
            // An unanchored window keeps its initial icon_state.
            _sprite.LayerSetRsiState((uid, sprite), 0, window.Base + 0);
            return;
        }

        var dir = Dir(xform);
        var junction = 0;
        var mask = 0;
        foreach (var cdir in Cardinals)
        {
            // A border object skips its own axis.
            if (cdir == dir || cdir == Opposite(dir))
                continue;

            // findSmoothingNeighbors(): a window beside it facing the same way.
            if (FindWindow(grid, tile + Step(cdir), dir, removed, uid))
                junction |= cdir;

            // findSmoothingOnTurf(): a window on its tile facing that way.
            if (FindWindow(grid, tile, cdir, removed, uid))
                mask |= cdir;
        }

        var state = mask == 0 || !window.Corners ? $"{window.Base}{junction}" : $"{window.Base}{junction}-c{mask}";
        _sprite.LayerSetRsiState((uid, sprite), 0, state);
    }

    private bool FindWindow(Entity<MapGridComponent> grid, Vector2i tile, int facing, EntityUid? removed, EntityUid self)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (ent == removed || ent == self || !HasComp<VgDirectionalWindowIconComponent>(ent.Value))
                continue;

            if (Dir(Transform(ent.Value)) == facing)
                return true;
        }

        return false;
    }

    private static int Dir(TransformComponent xform) => xform.LocalRotation.GetCardinalDir() switch
    {
        Direction.North => North,
        Direction.East => East,
        Direction.West => West,
        _ => South,
    };

    private static int Opposite(int dir) => dir switch
    {
        North => South, South => North, East => West, West => East, _ => 0,
    };

    private static Vector2i Step(int dir)
    {
        var x = (dir & East) != 0 ? 1 : (dir & West) != 0 ? -1 : 0;
        var y = (dir & North) != 0 ? 1 : (dir & South) != 0 ? -1 : 0;
        return new Vector2i(x, y);
    }
}
