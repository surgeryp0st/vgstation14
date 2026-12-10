// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Tools;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Robust.Server.GameObjects;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 /obj/machinery attackby() for WRENCHMOVE | FIXED2WORK | WELD_FIXED machines (machinery.dm, objs.dm
///     wrenchAnchor(), weldToFloor()): a wrench bolts it down or frees it, a welder welds it down or cuts it loose.
/// </summary>
public sealed class VgWrenchableSystem : EntitySystem
{
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWrenchableComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgWrenchableComponent, InteractUsingEvent>(OnInteractUsing);
    }

    /// <summary>A map's vg13 state (or anchored) bolts it down; anything already anchored counts as bolted.</summary>
    private void OnMapInit(Entity<VgWrenchableComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (ent.Comp.State == 0 && (ent.Comp.Anchored || xform.Anchored))
            ent.Comp.State = 1;
        if (!ent.Comp.Weld && ent.Comp.State > 1)
            ent.Comp.State = 1;
        if (ent.Comp.State > 0 && !xform.Anchored)
            _transform.AnchorEntity(ent, xform);
        else if (ent.Comp.State == 0 && xform.Anchored)
            _transform.Unanchor(ent, xform);
        var ev = new VgWrenchStateChangedEvent(0, ent.Comp.State);
        RaiseLocalEvent(ent, ref ev);
    }

    public bool Welded(EntityUid uid)
    {
        return TryComp<VgWrenchableComponent>(uid, out var comp) && comp.State == 2;
    }

    private void SetState(Entity<VgWrenchableComponent> ent, int state)
    {
        var old = ent.Comp.State;
        ent.Comp.State = state;
        var ev = new VgWrenchStateChangedEvent(old, state);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnInteractUsing(Entity<VgWrenchableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var uid = ent.Owner;
        var user = args.User;
        var used = args.Used;

        if (_tool.Is(used, VgToolUseSystem.Wrench))
        {
            args.Handled = true;
            if (ent.Comp.State == 2 && ent.Comp.Weld)
            {
                _vgPopup.Self(user, Loc.GetString("vg-wrench-unweld-first", ("target", uid)), null);
                return;
            }

            var attempt = new VgWrenchAttemptEvent(user);
            RaiseLocalEvent(uid, ref attempt);
            if (attempt.Cancelled)
            {
                if (attempt.Reason != null)
                    _vgPopup.Self(user, attempt.Reason, null);
                return;
            }

            if (!Transform(uid).Anchored && !OnFloor(uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-wrench-space", ("target", uid)), null);
                return;
            }

            var anchored = Transform(uid).Anchored;
            _vgPopup.Visible(user, Loc.GetString(anchored ? "vg-wrench-unbolt-start" : "vg-wrench-bolt-start", ("user", user), ("target", uid)),
                Loc.GetString(anchored ? "vg-wrench-unbolt-start-self" : "vg-wrench-bolt-start-self", ("target", uid)), null);
            _tool.Sound(used, user);
            _tool.Use(user, used, uid, ent.Comp.WrenchSeconds,
                () => Transform(uid).Anchored == anchored && !Welded(uid),
                () =>
                {
                    var comp = Comp<VgWrenchableComponent>(uid);
                    var again = new VgWrenchAttemptEvent(user);
                    RaiseLocalEvent(uid, ref again);
                    if (again.Cancelled)
                        return;
                    var xform = Transform(uid);
                    if (xform.Anchored)
                        _transform.Unanchor(uid, xform);
                    else if (!OnFloor(uid) || !_transform.AnchorEntity(uid, xform))
                        return;
                    _tool.Say(user, uid, Transform(uid).Anchored ? "vg-wrench-bolt" : "vg-wrench-unbolt");
                    SetState((uid, comp), Transform(uid).Anchored ? 1 : 0);
                });
            return;
        }

        if (ent.Comp.Weld && _tool.Is(used, VgToolUseSystem.Welder))
        {
            args.Handled = true;
            if (!Transform(uid).Anchored)
            {
                _vgPopup.Self(user, Loc.GetString("vg-weld-secure-first", ("target", uid)), null);
                return;
            }

            if (!_tool.Lit(used))
                return;
            var welded = ent.Comp.State == 2;
            _vgPopup.Visible(user, Loc.GetString(welded ? "vg-weld-unweld-start" : "vg-weld-weld-start", ("user", user), ("target", uid)),
                Loc.GetString(welded ? "vg-weld-unweld-start-self" : "vg-weld-weld-start-self", ("target", uid)), null);
            _tool.Sound(used, user);
            _tool.Use(user, used, uid, 2f,
                () => Comp<VgWrenchableComponent>(uid).State == (welded ? 2 : 1) && Transform(uid).Anchored,
                () =>
                {
                    var comp = Comp<VgWrenchableComponent>(uid);
                    SetState((uid, comp), welded ? 1 : 2);
                    _tool.Say(user, uid, welded ? "vg-weld-unweld" : "vg-weld-weld");
                }, fuel: 1);
        }
    }

    /// <summary>vg13 wrenchAnchor(): not to space.</summary>
    private bool OnFloor(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is { } tile && !tile.Tile.IsEmpty;
    }
}
