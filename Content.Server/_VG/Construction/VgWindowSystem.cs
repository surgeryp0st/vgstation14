using Content.Server._VG.DoAfter;
using Content.Server._VG.Tools;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's windows, grilles and rods (window.dm, grille.dm, misc.dm /obj/item/stack/rods): fastening windows and
///     their frames, welding loose windows into sheets, cutting grilles into rods, rods in hand into a grille, a
///     glass sheet on a grille into a window on the user's side, and a welder on rods into metal.
/// </summary>
public sealed class VgWindowSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgDoAfterSystem _vgDoAfter = default!;
    [Dependency] private VgToolUseSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string Rods = "MetalRod";
    private const string Steel = "Steel";
    private static readonly EntProtoId Grille = "VgGrille";

    // vg13 d_state (window.dm).
    private const int Loose = 0;
    private const int LooseFrame = 1;
    private const int UnsecureFrame = 2;
    private const int Secure = 3;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWindowComponent, MapInitEvent>(OnWindowInit);
        SubscribeLocalEvent<VgWindowComponent, InteractUsingEvent>(OnWindowInteract);
        SubscribeLocalEvent<VgGrilleComponent, InteractUsingEvent>(OnGrilleInteract);
        SubscribeLocalEvent<VgRodsComponent, UseInHandEvent>(OnRodsUse);
        SubscribeLocalEvent<VgRodsComponent, InteractUsingEvent>(OnRodsInteract);
    }

    #region Windows

    private void OnWindowInit(Entity<VgWindowComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.DState >= 0)
            return;
        var anchored = Transform(ent).Anchored;
        ent.Comp.DState = !anchored ? Loose : ent.Comp.Reinforced ? Secure : LooseFrame;
    }

    private void OnWindowInteract(Entity<VgWindowComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = ent.Comp.Reinforced
            ? TryReinforced(ent, args.User, args.Used)
            : TryPlain(ent, args.User, args.Used);
    }

    /// <summary>vg13's steps for a plain window: a screwdriver toggles it, a welder takes a loose one apart.</summary>
    private bool TryPlain(Entity<VgWindowComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        if (_tool.Is(used, VgToolUseSystem.Screwdriver))
        {
            var fastened = ent.Comp.DState != Loose;
            if (!fastened && !CanFasten(uid))
                return true;
            _tool.Sound(used, user);
            _tool.Say(user, uid, fastened ? "vg-window-unfasten" : "vg-window-fasten");
            ent.Comp.DState = fastened ? Loose : LooseFrame;
            SetAnchored(uid, !fastened);
            return true;
        }

        if (_tool.Is(used, VgToolUseSystem.Welder) && ent.Comp.DState == Loose)
            return WeldApart(ent, user, used, 0);
        return false;
    }

    /// <summary>vg13's steps for a reinforced window.</summary>
    private bool TryReinforced(Entity<VgWindowComponent> ent, EntityUid user, EntityUid used)
    {
        var uid = ent.Owner;
        var screw = _tool.Is(used, VgToolUseSystem.Screwdriver);
        var pry = _tool.Is(used, VgToolUseSystem.Crowbar);
        switch (ent.Comp.DState)
        {
            case Secure when screw:
                return Set(ent, user, used, "vg-window-frame-unfasten", UnsecureFrame);
            case UnsecureFrame when screw:
                return Set(ent, user, used, "vg-window-frame-fasten", Secure);
            case UnsecureFrame when pry:
                return Set(ent, user, used, "vg-window-frame-pry-out", LooseFrame);
            case LooseFrame when pry:
                return Set(ent, user, used, "vg-window-frame-pry-in", UnsecureFrame);
            case LooseFrame when screw:
                SetAnchored(uid, false);
                return Set(ent, user, used, "vg-window-floor-unfasten", Loose);
            case Loose when screw:
                if (!CanFasten(uid))
                    return true;
                SetAnchored(uid, true);
                return Set(ent, user, used, "vg-window-floor-fasten", LooseFrame);
            case Loose when _tool.Is(used, VgToolUseSystem.Welder):
                return WeldApart(ent, user, used, 1);
        }
        return false;
    }

    private bool Set(Entity<VgWindowComponent> ent, EntityUid user, EntityUid used, string id, int state)
    {
        _tool.Sound(used, user);
        _tool.Say(user, ent, id);
        ent.Comp.DState = state;
        return true;
    }

    /// <summary>vg13 WT.do_weld(user, src, 40, fuel) on a loose window: its sheets where it was.</summary>
    private bool WeldApart(Entity<VgWindowComponent> ent, EntityUid user, EntityUid used, int fuel)
    {
        if (!_tool.Lit(used, fuel))
            return true;
        var uid = ent.Owner;
        _tool.Say(user, uid, "vg-window-disassemble-start");
        _tool.Use(user, used, uid, 4f,
            () => _tool.Lit(used, fuel) && Comp<VgWindowComponent>(uid).DState == Loose,
            () =>
            {
                _tool.Sound(used, user);
                _tool.Say(user, uid, "vg-window-disassemble");
                var window = Comp<VgWindowComponent>(uid);
                _stacks.SpawnAtPosition(window.SheetAmount, window.Sheet, Transform(uid).Coordinates);
                QueueDel(uid);
            }, fuel);
        return true;
    }

    /// <summary>vg13 only fastens to a floor (istype(loc, /turf/simulated)).</summary>
    private bool CanFasten(EntityUid uid)
    {
        return _turf.GetTileRef(Transform(uid).Coordinates) is { } tile && !tile.Tile.IsEmpty && !_turf.IsSpace(tile);
    }

    private void SetAnchored(EntityUid uid, bool anchored)
    {
        var xform = Transform(uid);
        if (anchored == xform.Anchored)
            return;
        if (anchored)
            _transform.AnchorEntity((uid, xform));
        else
            _transform.Unanchor(uid, xform);
    }

    #endregion

    #region Grilles

    private void OnGrilleInteract(Entity<VgGrilleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var used = args.Used;
        var uid = ent.Owner;

        if (_tool.Is(used, VgToolUseSystem.Wirecutter))
        {
            args.Handled = true;
            _tool.Sound(used, user);
            _stacks.SpawnAtPosition(2, ent.Comp.Rods, Transform(uid).Coordinates);
            QueueDel(uid);
            return;
        }

        if (_tool.Is(used, VgToolUseSystem.Screwdriver))
        {
            args.Handled = true;
            var anchored = Transform(uid).Anchored;
            if (!anchored && !CanFasten(uid))
                return;
            _tool.Sound(used, user);
            SetAnchored(uid, !anchored);
            _tool.Say(user, uid, anchored ? "vg-grille-unfasten" : "vg-grille-fasten");
            return;
        }

        if (TryComp<StackComponent>(used, out var stack) && WindowFor(stack) is { } window)
        {
            args.Handled = true;
            PlaceWindow(uid, user, (used, stack), window);
        }
    }

    /// <summary>vg13: the first window in the glass's recipes.</summary>
    private EntProtoId? WindowFor(StackComponent stack)
    {
        if (!_proto.TryIndex<VgStackRecipesPrototype>(stack.StackTypeId, out var recipes))
            return null;
        foreach (var recipe in recipes.Recipes)
        {
            if (recipe.Result is { } result && _proto.Index(result).TryGetComponent<VgWindowComponent>(out _, EntityManager.ComponentFactory))
                return result;
        }
        return null;
    }

    /// <summary>
    ///     vg13 grille attackby() with glass: a loose window on the grille's side facing the user, who must stand
    ///     straight in front of it.
    /// </summary>
    private void PlaceWindow(EntityUid grille, EntityUid user, Entity<StackComponent> glass, EntProtoId window)
    {
        var from = _transform.GetWorldPosition(grille);
        var to = _transform.GetWorldPosition(user);
        var delta = to - from;
        if (delta.LengthSquared() < 0.01f || MathF.Abs(delta.X) > 0.1f && MathF.Abs(delta.Y) > 0.1f)
        {
            _vgPopup.Self(user, Loc.GetString("vg-grille-stand-in-front"), null);
            return;
        }

        var dir = new Angle(delta).GetCardinalDir();
        var coords = Transform(grille).Coordinates;
        _vgDoAfter.Start(user, 1f, grille, () =>
        {
            if (!Exists(grille) || !Exists(glass) || !_stacks.TryUse(glass.AsNullable(), 1))
                return;
            var made = Spawn(window, coords);
            _transform.SetLocalRotation(made, dir.ToAngle());
            SetAnchored(made, false);
        }, used: glass.Owner);
    }

    #endregion

    #region Rods

    /// <summary>vg13 rods attack_self(): two rods make a grille on the user's tile (1 s).</summary>
    private void OnRodsUse(Entity<VgRodsComponent> rods, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(rods, out var stack))
            return;
        var ent = (Entity<StackComponent>) (rods.Owner, stack);
        args.Handled = true;
        var user = args.User;
        if (_turf.GetTileRef(Transform(user).Coordinates) is not { } tile)
            return;

        foreach (var other in _turf.GetEntitiesInTile(_turf.GetTileCenter(tile)))
        {
            if (HasComp<VgGrilleComponent>(other))
                return;
        }

        if (ent.Comp.Count < 2)
        {
            _vgPopup.Self(user, Loc.GetString("vg-rods-need-two"), null);
            return;
        }

        _vgPopup.Self(user, Loc.GetString("vg-rods-grille-start"), null);
        var uid = ent.Owner;
        _vgDoAfter.Start(user, 1f, null, () =>
        {
            if (!TryComp<StackComponent>(uid, out var stack) || !_stacks.TryUse((uid, stack), 2))
                return;
            var made = Spawn(Grille, _turf.GetTileCenter(tile));
            if (!Transform(made).Anchored)
                _transform.AnchorEntity(made);
            _vgPopup.Self(user, Loc.GetString("vg-rods-grille"), null);
        }, used: uid);
    }

    /// <summary>vg13 rods attackby() with a lit welder: two rods into a metal sheet.</summary>
    private void OnRodsInteract(Entity<VgRodsComponent> rods, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(rods, out var stack) || !_tool.Is(args.Used, VgToolUseSystem.Welder))
            return;
        var ent = (Entity<StackComponent>) (rods.Owner, stack);
        args.Handled = true;
        var user = args.User;
        if (ent.Comp.Count < 2)
        {
            _vgPopup.Self(user, Loc.GetString("vg-rods-need-two"), null);
            return;
        }

        if (!_tool.Lit(args.Used, 0) || !_stacks.TryUse(ent.AsNullable(), 2))
            return;
        var sheet = _stacks.SpawnAtPosition(1, Steel, Transform(user).Coordinates);
        _hands.PickupOrDrop(user, sheet, dropNear: true);
        _tool.Say(user, ent, "vg-rods-weld");
    }

    #endregion
}
