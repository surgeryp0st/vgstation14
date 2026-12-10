using Content.Server._VG.Tools;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Popups;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's girders and walls (girders.dm attackby(), walls.dm and walls_reinforced.dm attackby()): building a wall
///     on a girder, and taking walls back down to girders and sheets, one tool at a time.
/// </summary>
public sealed class VgStructureSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgToolUseSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string Rods = "MetalRod";
    private const string Steel = "Steel";
    private const string Plasteel = "Plasteel";

    // vg13 d_state names (walls_reinforced.dm).
    private const int Completed = 0;
    private const int CoverExposed = 1;
    private const int CoverUnsecured = 2;
    private const int CoverWeakened = 3;
    private const int CoverRemoved = 4;
    private const int RodsUnsecured = 5;
    private const int RodsCut = 6;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGirderComponent, MapInitEvent>(OnGirderInit);
        SubscribeLocalEvent<VgGirderComponent, InteractUsingEvent>(OnGirderInteract);
        SubscribeLocalEvent<VgGirderComponent, AnchorStateChangedEvent>(OnGirderAnchor);
        SubscribeLocalEvent<VgWallComponent, MapInitEvent>(OnWallInit);
        SubscribeLocalEvent<VgWallComponent, InteractUsingEvent>(OnWallInteract);
        SubscribeLocalEvent<VgWallComponent, ExaminedEvent>(OnWallExamined);
    }

    #region Girder

    private void OnGirderInit(Entity<VgGirderComponent> ent, ref MapInitEvent args)
    {
        UpdateGirder(ent);
    }

    private void OnGirderAnchor(Entity<VgGirderComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateGirder(ent);
    }

    /// <summary>vg13 /obj/structure/girder/update_icon(), names included.</summary>
    private void UpdateGirder(Entity<VgGirderComponent> ent)
    {
        var anchored = Transform(ent).Anchored;
        var reinforced = ent.Comp.State != 0;
        var state = (anchored, reinforced) switch
        {
            (true, true) => ent.Comp.StateReinforced,
            (true, false) => ent.Comp.StateGirder,
            (false, true) => ent.Comp.StateReinforcedDisplaced,
            _ => ent.Comp.StateDisplaced,
        };
        _appearance.SetData(ent, VgStructureVisuals.State, state);

        if (ent.Comp.Sheet != Steel)
            return; // A wooden girder keeps its name.
        var name = (anchored, reinforced) switch
        {
            (true, true) => "vg-girder-name-reinforced",
            (true, false) => "vg-girder-name",
            (false, true) => "vg-girder-name-reinforced-displaced",
            _ => "vg-girder-name-displaced",
        };
        _meta.SetEntityName(ent, Loc.GetString(name));
    }

    private void OnGirderInteract(Entity<VgGirderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = TryGirder(ent, args.User, args.Used);
    }

    private bool TryGirder(Entity<VgGirderComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var girder = ent.Comp;
        var time = girder.Time;
        var state = girder.State;
        var anchored = Transform(uid).Anchored;
        bool Same() => TryComp<VgGirderComponent>(uid, out var g) && g.State == state && Transform(uid).Anchored == anchored;

        if (_tool.Is(used, VgToolUseSystem.Wrench))
        {
            if (state == 0 && anchored)
            {
                _tool.Sound(used, user);
                _tool.Say(user, uid, "vg-girder-disassemble-start");
                _tool.Use(user, used, uid, time, Same, () =>
                {
                    _tool.Say(user, uid, "vg-girder-disassemble");
                    _stacks.SpawnAtPosition(girder.SheetAmount, girder.Sheet, Transform(uid).Coordinates);
                    QueueDel(uid);
                });
                return true;
            }

            if (state == 0 && !OnFloor(uid))
            {
                _vgPopup.Self(user, Loc.GetString("vg-girder-cant-secure", ("target", uid),
                    ("space", OnSpace(uid))), null);
                return true;
            }

            // A loose plain girder is secured; a reinforced one is secured or loosened.
            _tool.Sound(used, user);
            _tool.Say(user, uid, anchored ? "vg-girder-unsecure-start" : "vg-girder-secure-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                SetAnchored(uid, !anchored);
                _tool.Say(user, uid, anchored ? "vg-girder-unsecure" : "vg-girder-secure");
            });
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Screwdriver) && state is 1 or 2)
        {
            var id = state == 2 ? "vg-girder-struts-unsecure" : "vg-girder-struts-secure";
            _tool.Sound(used, user);
            _tool.Say(user, uid, $"{id}-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                _tool.Say(user, uid, id);
                SetGirderState((uid, girder), state == 2 ? 1 : 2);
            });
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Wirecutter) && state == 1)
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, "vg-girder-struts-remove-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                _tool.Say(user, uid, "vg-girder-struts-remove");
                _stacks.SpawnAtPosition(2, Rods, Transform(uid).Coordinates);
                SetGirderState((uid, girder), 0);
            });
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Crowbar) && state == 0 && anchored)
        {
            _tool.Sound(used, user);
            _tool.Say(user, uid, "vg-girder-dislodge-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                _tool.Say(user, uid, "vg-girder-dislodge");
                SetAnchored(uid, false);
            });
            return true;
        }

        if (!TryComp<StackComponent>(used, out var stack))
            return false;

        // vg13 checks the stack before it starts and again when it's done.
        bool Enough(int n) => TryComp<StackComponent>(used, out var s) && s.Count >= n;

        if (stack.StackTypeId == Rods && state == 0 && girder.Sheet == Steel)
        {
            if (!Enough(2))
            {
                _vgPopup.Self(user, Loc.GetString("vg-girder-struts-more-rods"), null);
                return true;
            }

            _tool.Say(user, uid, "vg-girder-struts-insert-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                if (!Enough(2) || !_stacks.TryUse((used, Comp<StackComponent>(used)), 2))
                {
                    _vgPopup.Self(user, Loc.GetString("vg-girder-struts-more-rods"), null);
                    return;
                }
                _tool.Say(user, uid, "vg-girder-struts-insert");
                SetGirderState((uid, girder), 1);
            });
            return true;
        }

        if (stack.StackTypeId == Steel && state == 0 && girder.Wall is { } wall)
        {
            // vg13 makes a false wall of a loose girder; we have none yet.
            if (!anchored || !Enough(2))
                return true;

            _tool.Say(user, uid, "vg-girder-plating-start");
            _tool.Use(user, used, uid, time, Same, () =>
            {
                if (!Enough(2) || !_stacks.TryUse((used, Comp<StackComponent>(used)), 2))
                    return;
                _tool.Say(user, uid, "vg-girder-plating");
                Replace(uid, wall);
            });
            return true;
        }

        if (stack.StackTypeId == Plasteel && girder.ReinforcedWall is { } rwall)
        {
            // vg13: a false reinforced wall when loose (none yet); plating on a secured reinforced girder.
            if (!anchored || state != 2)
                return true;

            _tool.Say(user, uid, "vg-girder-reinforced-plating-start");
            _tool.Use(user, used, uid, 5f, Same, () =>
            {
                if (!Enough(1) || !_stacks.TryUse((used, Comp<StackComponent>(used)), 1))
                    return;
                _tool.Say(user, uid, "vg-girder-reinforced-plating");
                var made = Replace(uid, rwall);
                if (TryComp<VgWallComponent>(made, out var w))
                    SetDState((made, w), CoverRemoved);
                else
                    Log.Error($"{rwall} made from a reinforced girder has no VgWall component.");
            });
            return true;
        }

        return false;
    }

    private void SetGirderState(Entity<VgGirderComponent> ent, int state)
    {
        ent.Comp.State = state;
        UpdateGirder(ent);
    }

    private void SetAnchored(EntityUid uid, bool anchored)
    {
        var xform = Transform(uid);
        if (anchored)
            _transform.AnchorEntity((uid, xform));
        else
            _transform.Unanchor(uid, xform);
    }

    /// <summary>vg13 istype(loc, /turf/simulated/floor).</summary>
    private bool OnFloor(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is { } tile && !tile.Tile.IsEmpty && !_turf.IsSpace(tile);
    }

    private bool OnSpace(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is not { } tile || tile.Tile.IsEmpty || _turf.IsSpace(tile);
    }

    /// <summary>vg13 ChangeTurf() and qdel(src): the new thing where the old one was, anchored.</summary>
    private EntityUid Replace(EntityUid old, string proto)
    {
        var xform = Transform(old);
        var made = Spawn(proto, xform.Coordinates);
        QueueDel(old);
        if (!Transform(made).Anchored)
            _transform.AnchorEntity(made);
        return made;
    }

    #endregion

    #region Walls

    private void OnWallInit(Entity<VgWallComponent> ent, ref MapInitEvent args)
    {
        UpdateWall(ent);
    }

    private void SetDState(Entity<VgWallComponent> ent, int state)
    {
        ent.Comp.DState = state;
        UpdateWall(ent);
    }

    /// <summary>vg13 /turf/simulated/wall/r_wall/update_icon(): r_wall-[d_state] while it is open.</summary>
    private void UpdateWall(Entity<VgWallComponent> ent)
    {
        _appearance.SetData(ent, VgStructureVisuals.State,
            ent.Comp.DState == Completed ? "" : $"{ent.Comp.DStatePrefix}{ent.Comp.DState}");
    }

    private void OnWallExamined(Entity<VgWallComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Reinforced && ent.Comp.DState != Completed)
            args.PushMarkup(Loc.GetString($"vg-rwall-examine-{ent.Comp.DState}"));
    }

    private void OnWallInteract(Entity<VgWallComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = ent.Comp.Reinforced ? TryReinforced(ent, args.User, args.Used) : TryWall(ent, args.User, args.Used);
    }

    /// <summary>vg13 /turf/simulated/wall/attackby(): a lit welder slices the outer plating off (10 s, 1 fuel).</summary>
    private bool TryWall(Entity<VgWallComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.Is(used, VgToolUseSystem.Welder))
            return false;
        if (!_tool.Lit(used))
            return true;

        var uid = ent.Owner;
        _tool.Sound(VgToolUseSystem.WelderSound, uid);
        _tool.Say(user, uid, "vg-wall-slice-start");
        _tool.Use(user, used, uid, 10f, () => _tool.Lit(used), () =>
        {
            _tool.Sound(VgToolUseSystem.WelderSound, uid);
            _tool.Say(user, uid, "vg-wall-slice");
            Dismantle(uid);
        }, fuel: 1);
        return true;
    }

    /// <summary>
    ///     vg13 /turf/simulated/wall/r_wall/attackby(): each d_state has one tool forward (taking it apart) and one
    ///     back.
    /// </summary>
    private bool TryReinforced(Entity<VgWallComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var d = ent.Comp.DState;

        switch (d)
        {
            case Completed when _tool.Is(used, VgToolUseSystem.Wirecutter):
                _tool.Sound(used, user);
                SetDState(ent, CoverExposed);
                _tool.Say(user, uid, "vg-rwall-cut-grille");
                return true;
            case CoverExposed when _tool.Is(used, VgToolUseSystem.Screwdriver):
                return Step(ent, user, used, 4f, "vg-rwall-unsecure-cover", CoverUnsecured);
            case CoverExposed when _tool.Is(used, VgToolUseSystem.Welder):
                return Weld(ent, user, used, 4f, "vg-rwall-mend-grille", Completed, 0);
            case CoverUnsecured when _tool.Is(used, VgToolUseSystem.Welder):
                return Weld(ent, user, used, 6f, "vg-rwall-slice-cover", CoverWeakened, 0);
            case CoverUnsecured when _tool.Is(used, VgToolUseSystem.Screwdriver):
                return Step(ent, user, used, 4f, "vg-rwall-secure-cover", CoverExposed);
            case CoverWeakened when _tool.Is(used, VgToolUseSystem.Crowbar):
                return Step(ent, user, used, 10f, "vg-rwall-pry-cover", CoverRemoved, () =>
                {
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    _stacks.SpawnAtPosition(1, ent.Comp.Sheet, Transform(uid).Coordinates);
                });
            case CoverWeakened when _tool.Is(used, VgToolUseSystem.Welder):
                return Weld(ent, user, used, 6f, "vg-rwall-fix-cover", CoverUnsecured, 0);
            case CoverRemoved when _tool.Is(used, VgToolUseSystem.Wrench):
                return Step(ent, user, used, 4f, "vg-rwall-loosen-rods", RodsUnsecured);
            case CoverRemoved when TryComp<StackComponent>(used, out var stack) && stack.StackTypeId == Plasteel:
                _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                _tool.Say(user, uid, "vg-rwall-install-cover-start");
                _tool.Use(user, used, uid, 5f, () => StillAt(uid, CoverRemoved), () =>
                {
                    if (!TryComp<StackComponent>(used, out var s) || !_stacks.TryUse((used, s), 1))
                        return;
                    SetDState((uid, Comp<VgWallComponent>(uid)), Completed);
                    _tool.Say(user, uid, "vg-rwall-install-cover");
                });
                return true;
            case RodsUnsecured when _tool.Is(used, VgToolUseSystem.Welder):
                return Weld(ent, user, used, 10f, "vg-rwall-slice-rods", RodsCut, 0);
            case RodsUnsecured when _tool.Is(used, VgToolUseSystem.Wrench):
                return Step(ent, user, used, 4f, "vg-rwall-tighten-rods", CoverRemoved);
            case RodsCut when _tool.Is(used, VgToolUseSystem.Crowbar):
                return Step(ent, user, used, 10f, "vg-rwall-pry-inner", RodsCut, () =>
                {
                    _tool.Sound(VgToolUseSystem.DeconstructSound, uid);
                    Dismantle(uid);
                });
            case RodsCut when _tool.Is(used, VgToolUseSystem.Welder):
                return Weld(ent, user, used, 10f, "vg-rwall-mend-rods", RodsUnsecured, 1);
        }

        return false;
    }

    private bool StillAt(EntityUid uid, int state)
    {
        return TryComp<VgWallComponent>(uid, out var wall) && wall.DState == state;
    }

    /// <summary>A timed tool step from one d_state to the next (vg13 "if(do_after(...) && d_state == X)").</summary>
    private bool Step(Entity<VgWallComponent> ent, EntityUid user, EntityUid used, float time, string id, int next,
        Action? extra = null, int fuel = 0, bool weld = false)
    {
        var uid = ent.Owner;
        var from = ent.Comp.DState;
        if (weld)
            _tool.Sound(VgToolUseSystem.WelderSound, uid);
        else
            _tool.Sound(used, user);
        _tool.Say(user, uid, $"{id}-start");
        _tool.Use(user, used, uid, time, () => StillAt(uid, from) && (!weld || _tool.Lit(used, fuel)), () =>
        {
            _tool.Say(user, uid, id);
            if (weld)
                _tool.Sound(VgToolUseSystem.WelderSound, uid);
            if (next != from)
                SetDState((uid, Comp<VgWallComponent>(uid)), next);
            extra?.Invoke();
        }, fuel);
        return true;
    }

    /// <summary>vg13 WT.do_weld(user, src, time, fuel): only with a lit welder.</summary>
    private bool Weld(Entity<VgWallComponent> ent, EntityUid user, EntityUid used, float time, string id, int next, int fuel)
    {
        if (!_tool.Lit(used, fuel))
            return true;
        return Step(ent, user, used, time, id, next, fuel: fuel, weld: true);
    }

    /// <summary>
    ///     vg13 dismantle_wall(): a plain wall leaves two sheets and its girder; a reinforced one one plasteel and a
    ///     reinforced girder.
    /// </summary>
    public void Dismantle(EntityUid uid)
    {
        if (!TryComp<VgWallComponent>(uid, out var wall))
            return;
        var coords = Transform(uid).Coordinates;
        _stacks.SpawnAtPosition(wall.Reinforced ? 1 : 2, wall.Sheet, coords);
        Replace(uid, wall.Girder);
    }

    #endregion
}
