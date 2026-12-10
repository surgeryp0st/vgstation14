using Content.Server._VG.Tools;
using Content.Server.Stack;
using Content.Shared._VG.Construction;
using Content.Shared._VG.Popups;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Map;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13's tables and racks (tables_racks.dm, table_rack_parts.dm): parts make a table where they're used, a wrench
///     takes a table back to its parts and parts back to sheets, and rods, glass or grass turn plain parts into other
///     parts.
/// </summary>
public sealed class VgTableSystem : EntitySystem
{
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgToolUseSystem _tool = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string Rods = "MetalRod";
    private const string GlassSheet = "Glass";
    private const string GrassTile = "FloorTileGrass";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTablePartsComponent, UseInHandEvent>(OnPartsUse);
        SubscribeLocalEvent<VgTablePartsComponent, AfterInteractEvent>(OnPartsAfterInteract);
        SubscribeLocalEvent<VgTablePartsComponent, InteractUsingEvent>(OnPartsInteractUsing);
        SubscribeLocalEvent<VgTableComponent, InteractUsingEvent>(OnTableInteractUsing);
    }

    #region Parts

    /// <summary>vg13 attack_self(): the table or rack on the user's tile.</summary>
    private void OnPartsUse(Entity<VgTablePartsComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Place(ent, args.User, Transform(args.User).Coordinates);
    }

    /// <summary>vg13 preattack() on a turf next to the user.</summary>
    private void OnPartsAfterInteract(Entity<VgTablePartsComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target != null || ent.Comp.Rack)
            return;
        args.Handled = true;
        Place(ent, args.User, args.ClickLocation);
    }

    private void Place(Entity<VgTablePartsComponent> ent, EntityUid user, EntityCoordinates coords)
    {
        if (_turf.GetTileRef(coords) is not { } tile)
            return;

        if (!ent.Comp.Rack)
        {
            foreach (var other in _turf.GetEntitiesInTile(_turf.GetTileCenter(tile)))
            {
                if (HasComp<VgTableComponent>(other) && !Comp<VgTableComponent>(other).Rack)
                {
                    _vgPopup.Self(user, Loc.GetString("vg-table-already"), null);
                    return;
                }
            }

            // vg13 T.density: a wall's tile.
            if (_turf.IsTileBlocked(tile, CollisionGroup.Impassable))
            {
                _vgPopup.Self(user, Loc.GetString("vg-table-cant-build"), null);
                return;
            }
        }

        var made = Spawn(ent.Comp.Table, _turf.GetTileCenter(tile));
        if (!Transform(made).Anchored)
            _transform.AnchorEntity(made);
        QueueDel(ent);
    }

    private void OnPartsInteractUsing(Entity<VgTablePartsComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var used = args.Used;
        var parts = ent.Comp;

        // vg13 drops them at the user's feet.
        var coords = Transform(user).Coordinates;
        if (_tool.Is(used, VgToolUseSystem.Wrench))
        {
            args.Handled = true;
            _stacks.SpawnAtPosition(parts.SheetAmount, parts.Sheet, coords);
            if (parts.Extra is { } extra)
                _stacks.SpawnAtPosition(parts.ExtraAmount, extra, coords);
            QueueDel(ent);
            return;
        }

        if (!TryComp<StackComponent>(used, out var stack))
            return;

        if (stack.StackTypeId == Rods && parts.Reinforce is { } reinforced)
        {
            args.Handled = true;
            if (!_stacks.TryUse((used, stack), 4))
            {
                _vgPopup.Self(user, Loc.GetString("vg-table-parts-more-rods"), null);
                return;
            }
            Upgrade(ent, user, reinforced, Loc.GetString("vg-table-parts-reinforce", ("target", ent.Owner)));
        }
        else if (stack.StackTypeId == GlassSheet && parts.Glass is { } glass)
        {
            args.Handled = true;
            if (_stacks.TryUse((used, stack), 1))
                Upgrade(ent, user, glass, Loc.GetString("vg-table-parts-glass", ("target", ent.Owner)));
        }
        else if (stack.StackTypeId == GrassTile && parts.Grass is { } poker)
        {
            args.Handled = true;
            if (_stacks.TryUse((used, stack), 1))
                Upgrade(ent, user, poker, null, Loc.GetString("vg-table-parts-grass", ("user", user)));
        }
    }

    /// <summary>vg13 new /obj/item/weapon/table_parts/...(user.loc) and qdel(src): the new parts at the user's feet.</summary>
    private void Upgrade(EntityUid old, EntityUid user, string proto, string? self, string? others = null)
    {
        Spawn(proto, Transform(user).Coordinates);
        QueueDel(old);
        if (others != null)
            _vgPopup.Visible(user, others, others, null);
        else if (self != null)
            _vgPopup.Self(user, self, null);
    }

    #endregion

    #region Tables

    private void OnTableInteractUsing(Entity<VgTableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var used = args.Used;
        var uid = ent.Owner;
        var table = ent.Comp;

        if (table.Reinforced && _tool.Is(used, VgToolUseSystem.Welder))
        {
            if (!_tool.Lit(used, 0))
                return;
            args.Handled = true;
            var weakened = table.Weakened;
            _vgPopup.Self(user, Loc.GetString(weakened ? "vg-table-strengthen-start" : "vg-table-weaken-start"), null);
            _tool.Sound(VgToolUseSystem.WelderSound, uid);
            _tool.Use(user, used, uid, 5f,
                () => _tool.Lit(used, 0) && Comp<VgTableComponent>(uid).Weakened == weakened,
                () =>
                {
                    Comp<VgTableComponent>(uid).Weakened = !weakened;
                    _vgPopup.Self(user, Loc.GetString(weakened ? "vg-table-strengthen" : "vg-table-weaken"), null);
                });
            return;
        }

        // vg13 can_disassemble(): a strong reinforced table can't.
        if (!_tool.Is(used, VgToolUseSystem.Wrench) || table.Reinforced && !table.Weakened)
            return;
        args.Handled = true;

        if (table.Rack)
        {
            _tool.Sound(used, user);
            Disassemble(ent);
            return;
        }

        _vgPopup.Self(user, Loc.GetString("vg-table-disassemble-start"), null);
        _tool.Sound(used, user);
        _tool.Use(user, used, uid, 5f, () => true, () => Disassemble((uid, Comp<VgTableComponent>(uid))));
    }

    /// <summary>vg13 destroy(): its parts where it stood.</summary>
    public void Disassemble(Entity<VgTableComponent> ent)
    {
        Spawn(ent.Comp.Parts, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    #endregion
}
