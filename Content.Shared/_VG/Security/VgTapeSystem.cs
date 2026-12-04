using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;

namespace Content.Shared._VG.Security;

/// <summary>vg13 police, engineering, atmospherics and biohazard tape. See <see cref="VgTapeRollComponent"/>.</summary>
public sealed class VgTapeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgPopupSystem _popup = default!;

    private const int Dense = (int) (CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTapeRollComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgTapeRollComponent, GotUnequippedHandEvent>(OnDropped);
        SubscribeLocalEvent<VgTapeRollComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgTapeRollComponent, VgTapeDoorDoAfterEvent>(OnDoorDoAfter);
        SubscribeLocalEvent<VgTapeComponent, MapInitEvent>(OnTapeMapInit);
        SubscribeLocalEvent<VgTapeComponent, ComponentShutdown>(OnTapeShutdown);
        SubscribeLocalEvent<VgTapeComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<VgTapeComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgTapeComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgTapedDoorComponent, BeforeDoorOpenedEvent>((_, _, args) => args.Cancel());
        SubscribeLocalEvent<VgTapedDoorComponent, BeforeDoorClosedEvent>((_, _, args) => args.Cancel());
    }

    /// <summary>vg13 Cross(): lifted tape, thrown things and those with its access pass.</summary>
    private void OnPreventCollide(Entity<VgTapeComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.Lifted || HasComp<ThrownItemComponent>(args.OtherEntity) || _access.IsAllowed(args.OtherEntity, ent))
            args.Cancelled = true;
    }

    private (EntityUid Grid, MapGridComponent Comp, Vector2i Tile)? TileOf(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        return (grid, gridComp, _map.TileIndicesFor(grid, gridComp, _transform.GetMoverCoordinates(uid)));
    }

    private bool IsSpace(EntityUid grid, MapGridComponent comp, Vector2i tile)
    {
        return !_map.TryGetTileRef(grid, comp, tile, out var tileRef) || _turf.IsSpace(tileRef);
    }

    private void OnDropped(Entity<VgTapeRollComponent> ent, ref GotUnequippedHandEvent args)
    {
        // vg13 dropped(): laying is reset (though the icon isn't).
        ent.Comp.Start = null;
    }

    private void OnUseInHand(Entity<VgTapeRollComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (_net.IsServer)
            LayTape(ent, args.User);
    }

    /// <summary>vg13 lay_tape(): the first use places one end, the second runs the tape to the other.</summary>
    public bool LayTape(Entity<VgTapeRollComponent> ent, EntityUid user)
    {
        var roll = ent.Comp;
        var here = TileOf(user);
        if (!roll.Placing)
        {
            if (here is not { } start || IsSpace(start.Grid, start.Comp, start.Tile))
            {
                _popup.Self(user, Loc.GetString("vg-tape-space", ("roll", ent.Owner)), null);
                return false;
            }
            roll.Start = (start.Grid, start.Tile);
            roll.Placing = true;
            Dirty(ent);
            _popup.Self(user, Loc.GetString("vg-tape-first-end", ("roll", ent.Owner)), null, PopupType.Small);
            return false;
        }

        roll.Placing = false;
        Dirty(ent);
        if (here is not { } end || IsSpace(end.Grid, end.Comp, end.Tile))
        {
            _popup.Self(user, Loc.GetString("vg-tape-space", ("roll", ent.Owner)), null);
            return false;
        }
        if (roll.Start is not { } first || first.Grid != end.Grid
            || first.Tile.X != end.Tile.X && first.Tile.Y != end.Tile.Y)
        {
            _popup.Self(user, Loc.GetString("vg-tape-straight", ("roll", ent.Owner)), null, PopupType.Small);
            return false;
        }

        var vertical = first.Tile.X == end.Tile.X;
        var delta = vertical ? end.Tile.Y - first.Tile.Y : end.Tile.X - first.Tile.X;
        var step = vertical ? new Vector2i(0, Math.Sign(delta)) : new Vector2i(Math.Sign(delta), 0);
        var length = Math.Abs(delta) + 1;
        var dir = vertical ? "v" : "h";

        // vg13: nothing dense in the way (walls, or dense objects other than tape).
        for (var i = 0; i < length; i++)
        {
            var tile = first.Tile + step * i;
            var anchored = _map.GetAnchoredEntitiesEnumerator(end.Grid, end.Comp, tile);
            while (anchored.MoveNext(out var other))
            {
                if (HasComp<VgTapeComponent>(other) || !TryComp<PhysicsComponent>(other, out var body))
                    continue;
                if (body.CanCollide && body.Hard && (body.CollisionLayer & Dense) != 0)
                {
                    _popup.Self(user, Loc.GetString("vg-tape-blocked", ("roll", ent.Owner)), null);
                    return false;
                }
            }
        }

        for (var i = 0; i < length; i++)
        {
            var tile = first.Tile + step * i;
            var state = $"{roll.IconBase}_{dir}";
            var already = false;
            var anchored = _map.GetAnchoredEntitiesEnumerator(end.Grid, end.Comp, tile);
            while (anchored.MoveNext(out var other))
            {
                if (TryComp<VgTapeComponent>(other, out var existing) && existing.IconState == state)
                    already = true;
            }
            if (!already)
                SpawnTape(roll.Tape, _map.GridTileToLocal(end.Grid, end.Comp, tile), state);
        }

        if (length > 1)
        {
            _popup.Visible(user, Loc.GetString("vg-tape-finish-others", ("user", user), ("roll", ent.Owner)),
                Loc.GetString("vg-tape-finish-self", ("roll", ent.Owner)), null, PopupType.Small);
        }
        return true;
    }

    private EntityUid SpawnTape(string proto, EntityCoordinates coords, string state)
    {
        var tape = Spawn(proto, coords);
        var comp = Comp<VgTapeComponent>(tape);
        comp.IconState = state;
        Dirty(tape, comp);
        UpdateDoor(tape, comp);
        return tape;
    }

    /// <summary>vg13 preattack() tape_door(): taping an airlock shut takes three seconds.</summary>
    private void OnAfterInteract(Entity<VgTapeRollComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } door || !HasComp<AirlockComponent>(door))
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return;
        TryTapeDoor(ent, args.User, door);
    }

    public bool TryTapeDoor(Entity<VgTapeRollComponent> ent, EntityUid user, EntityUid door)
    {
        if (TapeOn(door) is { } existing)
        {
            _popup.Self(user, Loc.GetString("vg-tape-already", ("tape", existing)), null);
            return false;
        }
        _popup.Self(user, Loc.GetString("vg-tape-door-start", ("roll", ent.Owner)), null, PopupType.Small);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.DoorDelay, new VgTapeDoorDoAfterEvent(), ent, door, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
        return true;
    }

    private void OnDoorDoAfter(Entity<VgTapeRollComponent> ent, ref VgTapeDoorDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } door || !_net.IsServer)
            return;
        args.Handled = true;
        if (PlaceDoorTape(ent, door) != null)
            _popup.Self(args.User, Loc.GetString("vg-tape-door-done", ("roll", ent.Owner)), null, PopupType.Small);
    }

    /// <summary>Tapes a door shut, unless something's already taped there.</summary>
    public EntityUid? PlaceDoorTape(Entity<VgTapeRollComponent> ent, EntityUid door)
    {
        if (TapeOn(door) != null)
            return null;
        return SpawnTape(ent.Comp.Tape, _transform.GetMoverCoordinates(door), $"{ent.Comp.IconBase}_door");
    }

    /// <summary>Any tape on the tile of this entity.</summary>
    private EntityUid? TapeOn(EntityUid uid)
    {
        if (TileOf(uid) is not { } tile)
            return null;
        var anchored = _map.GetAnchoredEntitiesEnumerator(tile.Grid, tile.Comp, tile.Tile);
        while (anchored.MoveNext(out var other))
        {
            if (HasComp<VgTapeComponent>(other))
                return other;
        }
        return null;
    }

    private void OnTapeMapInit(Entity<VgTapeComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.IconState.Length == 0)
            ent.Comp.IconState = $"{ent.Comp.IconBase}_h";
        UpdateDoor(ent, ent.Comp);
    }

    /// <summary>Tape over a door (vg13 blocks_doors()) holds the doors on its tile.</summary>
    private void UpdateDoor(EntityUid tape, VgTapeComponent comp, bool removing = false)
    {
        if (!comp.IconState.EndsWith("_door") || TileOf(tape) is not { } tile)
            return;
        var anchored = _map.GetAnchoredEntitiesEnumerator(tile.Grid, tile.Comp, tile.Tile);
        while (anchored.MoveNext(out var other))
        {
            if (!HasComp<DoorComponent>(other) || HasComp<FirelockComponent>(other))
                continue;
            if (removing)
                RemComp<VgTapedDoorComponent>(other.Value);
            else
                EnsureComp<VgTapedDoorComponent>(other.Value);
        }
    }

    private void OnTapeShutdown(Entity<VgTapeComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(Transform(ent).GridUid ?? EntityUid.Invalid))
            UpdateDoor(ent, ent.Comp, true);
    }

    /// <summary>vg13 attack_hand(): help intent with access lifts or lowers it; otherwise it's broken.</summary>
    private void OnInteractHand(Entity<VgTapeComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (!_net.IsServer)
            return;
        var user = args.User;
        var help = !TryComp<VgIntentComponent>(user, out var intent) || intent.Intent == VgIntent.Help;
        if (help && _access.IsAllowed(user, ent))
        {
            _popup.Visible(user, Loc.GetString(ent.Comp.Lifted ? "vg-tape-pull-down" : "vg-tape-lift", ("user", user), ("tape", ent.Owner)),
                null, null, PopupType.Small);
            ent.Comp.Lifted = !ent.Comp.Lifted;
            Dirty(ent);
            return;
        }
        if (ent.Comp.Lifted)
            return;
        BreakTape(ent, user, null);
    }

    private void OnInteractUsing(Entity<VgTapeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (_net.IsServer)
            BreakTape(ent, args.User, args.Used);
    }

    /// <summary>vg13 breaktape(): on help intent without access, only something sharp breaks it.</summary>
    public bool BreakTape(Entity<VgTapeComponent> ent, EntityUid user, EntityUid? used)
    {
        var help = !TryComp<VgIntentComponent>(user, out var intent) || intent.Intent == VgIntent.Help;
        var sharp = used != null && CompOrNull<Content.Shared.Weapons.Melee.MeleeWeaponComponent>(used.Value)?.Damage.VgSharpness > 0;
        if (help && !sharp && !_access.IsAllowed(user, ent))
        {
            _popup.Self(user, used is { } item
                ? Loc.GetString("vg-tape-need-force-with", ("tape", ent.Owner), ("item", item))
                : Loc.GetString("vg-tape-need-force", ("tape", ent.Owner)), null, PopupType.Small);
            return false;
        }

        _popup.Visible(user, Loc.GetString("vg-tape-break", ("user", user), ("tape", ent.Owner)), null, null);
        DestroyRun(ent);
        return true;
    }

    /// <summary>vg13 destroy_tape(): the whole straight run it belongs to goes, both ways.</summary>
    private void DestroyRun(Entity<VgTapeComponent> ent)
    {
        var state = ent.Comp.IconState;
        Vector2i? axis = state.EndsWith("_h") ? new Vector2i(1, 0) : state.EndsWith("_v") ? new Vector2i(0, 1) : null;
        if (axis is { } step && TileOf(ent) is { } tile)
        {
            foreach (var sign in new[] { 1, -1 })
            {
                var cur = tile.Tile + step * sign;
                while (true)
                {
                    var found = false;
                    var anchored = _map.GetAnchoredEntitiesEnumerator(tile.Grid, tile.Comp, cur);
                    while (anchored.MoveNext(out var other))
                    {
                        if (TryComp<VgTapeComponent>(other, out var tape) && tape.IconState == state)
                        {
                            found = true;
                            QueueDel(other);
                        }
                    }
                    if (!found)
                        break;
                    cur += step * sign;
                }
            }
        }
        QueueDel(ent);
    }
}
