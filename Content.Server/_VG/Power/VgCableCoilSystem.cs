// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Power;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Power;

/// <summary>
///     vg13's cable laying (cable_coil/turf_place and cable_join, cable/cut). Server-side: it puts things on the map.
///     Clicking bare plating lays a piece from the turf's knot towards where you stand (on your own turf, the way
///     you face). Clicking a cable whose end points at you lays the piece that meets it on your turf; clicking a
///     stub that doesn't turns it into a cable running on towards you.
/// </summary>
public sealed class VgCableCoilSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private NodeGroupSystem _nodeGroup = default!;

    private const string CutPiece = "CableApcStack1";

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCableCoilComponent, AfterInteractEvent>(OnAfterInteract, before: [typeof(CableSystem)]);
        SubscribeLocalEvent<VgCableComponent, CableCuttingFinishedEvent>(OnCut, after: [typeof(CableSystem)]);
    }

    private void OnAfterInteract(Entity<VgCableCoilComponent> coil, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (args.Target is { } target)
        {
            if (!TryComp<VgCableComponent>(target, out var cable))
                return;
            args.Handled = true;
            Join(coil, (target, cable), args.User);
            return;
        }

        if (_transform.GetGrid(args.ClickLocation) is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        // The coil lays vg13 cable and nothing else.
        args.Handled = true;
        Place(coil, (gridUid, grid), _map.TileIndicesFor((gridUid, grid), args.ClickLocation), args.User, null);
    }

    /// <summary>vg13 turf_place(): a stub from the turf's knot. Returns the new cable.</summary>
    public EntityUid? Place(Entity<VgCableCoilComponent> coil, Entity<MapGridComponent> grid, Vector2i tile, EntityUid user, int? dir)
    {
        if (!UserTile(user, grid, out var userTile))
            return null;

        var delta = userTile - tile;
        if (Math.Abs(delta.X) > 1 || Math.Abs(delta.Y) > 1)
        {
            _popup.PopupEntity(Loc.GetString("vg-cable-too-far"), user, user);
            return null;
        }

        if (!Bare(grid, tile))
        {
            _popup.PopupEntity(Loc.GetString("vg-cable-floor-intact"), user, user);
            return null;
        }

        // Laying on the turf you stand on goes the way you face, otherwise towards you.
        var dirn = dir ?? (delta == Vector2i.Zero ? Byond(Transform(user).LocalRotation.GetDir()) : Byond(delta));

        foreach (var other in _map.GetAnchoredEntities(grid, tile))
        {
            if (TryComp<VgCableComponent>(other, out var there) && there.D1 == 0 && there.D2 == dirn)
            {
                _popup.PopupEntity(Loc.GetString("vg-cable-already-there"), user, user);
                return null;
            }
        }

        if (!_stack.TryUse(coil.Owner, 1))
            return null;

        var uid = SpawnAtPosition(coil.Comp.Cable, _map.GridTileToLocal(grid, grid, tile));
        var cable = EnsureComp<VgCableComponent>(uid);
        SetEnds((uid, cable), 0, dirn);
        return uid;
    }

    /// <summary>vg13 cable_join(): the coil used on a cable.</summary>
    public void Join(Entity<VgCableCoilComponent> coil, Entity<VgCableComponent> cable, EntityUid user)
    {
        var xform = Transform(cable);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;
        var tile = _map.TileIndicesFor((gridUid, grid), xform.Coordinates);
        if (!Bare((gridUid, grid), tile) || !UserTile(user, (gridUid, grid), out var userTile))
            return;

        var delta = userTile - tile;
        if (Math.Abs(delta.X) > 1 || Math.Abs(delta.Y) > 1)
        {
            _popup.PopupEntity(Loc.GetString("vg-cable-too-far"), user, user);
            return;
        }

        if (delta == Vector2i.Zero)
        {
            Place(coil, (gridUid, grid), tile, user, null);
            return;
        }

        var dirn = Byond(delta);
        if (cable.Comp.D1 == dirn || cable.Comp.D2 == dirn)
        {
            // It points at us: a stub on our turf that meets it.
            Place(coil, (gridUid, grid), userTile, user, Opposite(dirn));
            return;
        }

        if (cable.Comp.D1 != 0)
            return;

        // A stub that doesn't: it becomes a cable from where it went to where we are.
        var (d1, d2) = cable.Comp.D2 > dirn ? (dirn, cable.Comp.D2) : (cable.Comp.D2, dirn);
        foreach (var other in _map.GetAnchoredEntities((gridUid, grid), tile))
        {
            if (other != cable.Owner && TryComp<VgCableComponent>(other, out var there)
                && (there.D1 == d1 && there.D2 == d2 || there.D1 == d2 && there.D2 == d1))
            {
                _popup.PopupEntity(Loc.GetString("vg-cable-already-there"), user, user);
                return;
            }
        }

        if (!_stack.TryUse(coil.Owner, 1))
            return;
        SetEnds(cable, d1, d2);
    }

    /// <summary>Changes a cable's ends and has the power networks around it worked out again.</summary>
    public void SetEnds(Entity<VgCableComponent> cable, int d1, int d2)
    {
        cable.Comp.D1 = d1;
        cable.Comp.D2 = d2;
        Dirty(cable);

        if (!TryComp<NodeContainerComponent>(cable, out var container))
            return;
        foreach (var node in container.Nodes.Values)
        {
            if (node.NodeGroup is BaseNodeGroup group)
                _nodeGroup.QueueRemakeGroup(group);
            _nodeGroup.QueueReflood(node);
        }
    }

    // vg13 cut(): a cable between two edges is two pieces long, a stub one. SS14's cutting drops the first.
    private void OnCut(Entity<VgCableComponent> cable, ref CableCuttingFinishedEvent args)
    {
        if (args.Cancelled || cable.Comp.D1 == 0 || !EntityManager.IsQueuedForDeletion(cable))
            return;
        SpawnAtPosition(CutPiece, Transform(cable).Coordinates);
    }

    private bool UserTile(EntityUid user, Entity<MapGridComponent> grid, out Vector2i tile)
    {
        tile = default;
        var xform = Transform(user);
        if (xform.GridUid != grid.Owner)
            return false;
        tile = _map.TileIndicesFor(grid, xform.Coordinates);
        return true;
    }

    /// <summary>vg13 !intact and can_place_cables(): plating with no floor tile on it.</summary>
    private bool Bare(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var tileRef = _map.GetTileRef(grid, tile);
        if (tileRef.Tile.IsEmpty)
            return false;
        var def = _turf.GetContentTileDefinition(tileRef);
        return def.IsSubFloor && def.Sturdy;
    }

    private static int Byond(Vector2i delta)
    {
        return (delta.Y > 0 ? 1 : delta.Y < 0 ? 2 : 0) | (delta.X > 0 ? 4 : delta.X < 0 ? 8 : 0);
    }

    private static int Byond(Direction dir)
    {
        var vec = dir.ToIntVec();
        return Byond(new Vector2i(vec.X, vec.Y));
    }

    private static int Opposite(int dir)
    {
        return ((dir & 1) << 1) | ((dir & 2) >> 1) | ((dir & 4) << 1) | ((dir & 8) >> 1);
    }
}
