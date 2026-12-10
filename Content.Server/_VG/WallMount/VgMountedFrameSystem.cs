// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Server._VG.Tools;
using Content.Server.Stack;
using Content.Shared._VG.Popups;
using Content.Shared._VG.WallMount;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.WallMount;

/// <summary>
///     vg13's mountable frames (mountables.dm, frames.dm): a frame item used on a wall next to you becomes a wall
///     object on your tile, drawn onto that wall; a wrench takes the item back to sheets; the wall object's tool takes
///     it back down to the item.
/// </summary>
public sealed class VgMountedFrameSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMountedFrameComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgMountedFrameComponent, InteractUsingEvent>(OnFrameInteractUsing);
        SubscribeLocalEvent<VgWallTakedownComponent, InteractUsingEvent>(OnTakedown);
    }

    /// <summary>vg13 buildon_types: a wall.</summary>
    private bool IsWall(EntityUid uid) =>
        EntityManager.ComponentFactory.TryGetRegistration("Wall", out var wall) && HasComp(uid, wall.Type);

    /// <summary>vg13 /obj/item/mounted afterattack() and try_build().</summary>
    private void OnAfterInteract(Entity<VgMountedFrameComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !IsWall(wall))
            return;
        args.Handled = true;
        var user = args.User;
        var userXform = Transform(user);
        if (userXform.GridUid is not { } grid || !TryComp(grid, out MapGridComponent? gridComp))
            return;

        var tile = _maps.TileIndicesFor(grid, gridComp, userXform.Coordinates);
        var delta = _maps.TileIndicesFor(grid, gridComp, Transform(wall).Coordinates) - tile;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
        {
            _vgPopup.Self(user, Loc.GetString("vg-mounted-frame-next-to", ("frame", ent.Owner)), null);
            return;
        }

        var dir = new Vector2(delta.X, delta.Y).GetDir();
        var coords = _maps.GridTileToLocal(grid, gridComp, tile);
        if (WallItemOn(coords, dir))
        {
            _vgPopup.Self(user, Loc.GetString("vg-mounted-frame-occupied"), null);
            return;
        }

        if (ent.Comp.Floor && (_turf.GetTileRef(coords) is not { } floor || floor.Tile.IsEmpty || _turf.IsSpace(floor)))
        {
            _vgPopup.Self(user, Loc.GetString("vg-mounted-frame-bad-spot", ("frame", ent.Owner)), null);
            return;
        }

        // vg13 try_build() overrides (one APC to an area).
        var attempt = new VgMountAttemptEvent(user, coords);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        // vg13 New(loc, ndir): the object takes the wall's dir and is drawn onto it.
        var result = Spawn(ent.Comp.Result, coords);
        _transform.SetLocalRotation(result, dir.ToAngle());
        if (!Transform(result).Anchored)
            _transform.AnchorEntity(result);
        if (ent.Comp.Offset != 0)
        {
            var offset = EnsureComp<VgPixelOffsetComponent>(result);
            offset.Pixels = new Vector2(delta.X, delta.Y) * ent.Comp.Offset;
            Dirty(result, offset);
        }

        QueueDel(ent);
    }

    /// <summary>vg13 gotwallitem(): something already hangs on that wall from this tile.</summary>
    private bool WallItemOn(Robust.Shared.Map.EntityCoordinates coords, Direction dir)
    {
        foreach (var other in _lookup.GetEntitiesInRange(coords, 0.2f, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (TryComp<VgPixelOffsetComponent>(other, out var offset) && offset.Pixels != Vector2.Zero
                && offset.Pixels.GetDir() == dir)
                return true;
            if ((HasComp<WallMountComponent>(other) || HasComp<VgWallTakedownComponent>(other))
                && Transform(other).LocalRotation.GetCardinalDir() == dir)
                return true;
        }

        return false;
    }

    /// <summary>vg13 frame attackby(): a wrench gives back its sheets.</summary>
    private void OnFrameInteractUsing(Entity<VgMountedFrameComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Refund <= 0 || !_tool.Is(args.Used, VgToolUseSystem.Wrench))
            return;
        args.Handled = true;
        _tool.Sound(args.Used, args.User);
        _stacks.SpawnAtPosition(ent.Comp.Refund, ent.Comp.Material, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void OnTakedown(Entity<VgWallTakedownComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.Is(args.Used, ent.Comp.Tool))
            return;
        args.Handled = true;
        var uid = ent.Owner;
        var user = args.User;
        var used = args.Used;

        // vg13 extinguisher cabinet weld(): empty and open first.
        if (TryComp<ItemSlotsComponent>(uid, out var slots))
        {
            foreach (var slot in slots.Slots.Values)
            {
                if (slot.HasItem)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-mounted-takedown-full", ("target", uid)), null);
                    return;
                }
            }
        }

        if (_openable.IsClosed(uid))
        {
            _vgPopup.Self(user, Loc.GetString("vg-mounted-takedown-closed", ("target", uid)), null);
            return;
        }

        if (ent.Comp.Tool == VgToolUseSystem.Welder && !_tool.Lit(used))
            return;
        if (ent.Comp.Start != "")
            _vgPopup.Self(user, Loc.GetString(ent.Comp.Start, ("target", uid)), null);
        if (ent.Comp.Tool != VgToolUseSystem.Welder)
            _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
        _tool.Use(user, used, uid, ent.Comp.Seconds, () => true, () =>
        {
            if (ent.Comp.Tool == VgToolUseSystem.Welder)
                _tool.Sound(used, user);
            if (ent.Comp.Done != "")
                _vgPopup.Self(user, Loc.GetString(ent.Comp.Done, ("target", uid)), null);
            Spawn(ent.Comp.Frame, Transform(user).Coordinates);
            QueueDel(uid);
        }, fuel: ent.Comp.Tool == VgToolUseSystem.Welder ? 1 : 0);
    }
}

/// <summary>Raised on a frame before it's mounted from <see cref="Coords"/>; cancel it to refuse (with a message).</summary>
[ByRefEvent]
public record struct VgMountAttemptEvent(EntityUid User, Robust.Shared.Map.EntityCoordinates Coords, bool Cancelled = false);
