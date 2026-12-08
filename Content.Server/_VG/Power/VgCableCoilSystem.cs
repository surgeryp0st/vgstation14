// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Administration.Logs;
using Content.Server.Electrocution;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Power;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.NodeContainer;
using Content.Shared.Stacks;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Content.Server.Power.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Power;

/// <summary>
///     vg13's cable laying (cable_coil/turf_place and cable_join, cable/cut). Server-side: it puts things on the map.
///     Clicking bare plating lays a piece from the turf's knot towards where you stand (on your own turf, the way
///     you face). Clicking a cable whose end points at you lays the piece that meets it on your turf; clicking a
///     stub that doesn't turns it into a cable running on towards you. The cable takes the coil's colour and the
///     pieces cut from it keep it. A live cable may shock whoever lays onto it, joins it or cuts it (cable/shock).
/// </summary>
public sealed class VgCableCoilSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private NodeGroupSystem _nodeGroup = default!;

    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    private static readonly EntProtoId Coil = "VgCableCoil";
    private static readonly ProtoId<ToolQualityPrototype> Cutting = "Cutting";
    private static readonly ProtoId<ToolQualityPrototype> Pulsing = "Pulsing";

    /// <summary>The new cable's network exists a moment after it is laid; the shock waits for it.</summary>
    private static readonly TimeSpan ShockDelay = TimeSpan.FromSeconds(0.3);

    private readonly List<(EntityUid Cable, EntityUid User, TimeSpan At)> _laid = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<VgCableCoilComponent, MapInitEvent>(OnCoilInit);
        SubscribeLocalEvent<VgCableCoilComponent, StackSplitEvent>(OnSplit);
        SubscribeLocalEvent<VgCableCoilComponent, AfterInteractEvent>(OnAfterInteract, before: [typeof(CableSystem)]);
        SubscribeLocalEvent<VgCableComponent, InteractUsingEvent>(OnCableInteractUsing, before: [typeof(CableSystem)]);
    }

    private void OnCoilInit(Entity<VgCableCoilComponent> coil, ref MapInitEvent args)
    {
        if (coil.Comp.RandomColors is { Count: > 0 } colors)
            SetColor(coil, _random.Pick(colors));
    }

    // A piece taken off a coil is the coil's colour.
    private void OnSplit(Entity<VgCableCoilComponent> coil, ref StackSplitEvent args)
    {
        if (TryComp<VgCableCoilComponent>(args.NewId, out var piece))
            SetColor((args.NewId, piece), coil.Comp.Color);
    }

    public void SetColor(Entity<VgCableCoilComponent> coil, Color color)
    {
        coil.Comp.Color = color;
        Dirty(coil);
    }

    public override void Update(float frameTime)
    {
        for (var i = _laid.Count - 1; i >= 0; i--)
        {
            var (cable, user, at) = _laid[i];
            if (at > _timing.CurTime)
                continue;
            _laid.RemoveAt(i);
            if (Deleted(cable) || Deleted(user) || !TryComp<VgCableComponent>(cable, out var comp))
                continue;

            // vg13: if(C.shock(user, 50)) if(prob(50)) the piece is lost and a length of coil is left there.
            if (!Shock(cable, user, 0.5f) || !_random.Prob(0.5f))
                continue;
            SpawnCoil(Transform(cable).Coordinates, 1, comp.Color);
            QueueDel(cable);
        }
    }

    /// <summary>vg13 cable/shock(): a cable on a powered network shocks the user, prb times in a hundred.</summary>
    public bool Shock(EntityUid cable, EntityUid user, float prob, float siemens = 1f)
    {
        return _random.Prob(prob) && _electrocution.TryDoElectrifiedAct(cable, user, siemens);
    }

    /// <summary>A coil of that many lengths in that colour.</summary>
    public EntityUid SpawnCoil(EntityCoordinates coords, int amount, Color color)
    {
        var uid = SpawnAtPosition(Coil, coords);
        _stack.SetCount(uid, amount);
        if (TryComp<VgCableCoilComponent>(uid, out var coil))
            SetColor((uid, coil), color);
        return uid;
    }

    // vg13 cable/attackby(): anything that cuts, cuts it at once, unless it shocks you first.
    private void OnCableInteractUsing(Entity<VgCableComponent> cable, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        TryComp<ToolComponent>(args.Used, out var tool);
        var cutters = tool != null && _tool.HasQuality(args.Used, Cutting, tool);
        if (!cutters && !Sharp(args.Used, tool))
            return;
        args.Handled = true;

        // vg13 cable/heavyduty: wirecutters don't do it, though a knife does.
        if (cutters && cable.Comp.Heavy)
        {
            _popup.PopupEntity(Loc.GetString("vg-cable-heavy-tough", ("tool", args.Used)), args.User, args.User);
            return;
        }

        if (tool != null)
            _tool.PlayToolSound(args.Used, tool, null);
        if (Shock(cable, args.User, 0.5f))
            return;
        Cut(cable, args.User);
    }

    /// <summary>vg13 W.sharpness >= 1 && !W.is_multitool(): a knife, a scalpel, a shard.</summary>
    private bool Sharp(EntityUid used, ToolComponent? tool)
    {
        if (tool != null && _tool.HasQuality(used, Pulsing, tool))
            return false;
        return TryComp<MeleeWeaponComponent>(used, out var melee) && melee.Damage.VgSharpness >= 1f;
    }

    /// <summary>vg13 cut(): a cable between two edges is two lengths, a stub one, in the cable's colour.</summary>
    public void Cut(Entity<VgCableComponent> cable, EntityUid user)
    {
        var coords = Transform(cable).Coordinates;
        SpawnCoil(coords, cable.Comp.D1 != 0 ? 2 : 1, cable.Comp.Color);
        _popup.PopupEntity(Loc.GetString("vg-cable-cut-self"), user, user);
        _popup.PopupEntity(Loc.GetString("vg-cable-cut-others", ("user", user)), user, Filter.PvsExcept(user), true);
        _adminLogger.Add(LogType.CableCut, LogImpact.High, $"The {ToPrettyString(cable)} at {coords} was cut by {ToPrettyString(user)}.");
        QueueDel(cable);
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

        var color = coil.Comp.Color;
        if (!_stack.TryUse(coil.Owner, 1))
            return null;

        var uid = SpawnAtPosition(coil.Comp.Cable, _map.GridTileToLocal(grid, grid, tile));
        var cable = EnsureComp<VgCableComponent>(uid);
        cable.Color = color;
        SetEnds((uid, cable), 0, dirn);
        _laid.Add((uid, user, _timing.CurTime + ShockDelay));
        return uid;
    }

    /// <summary>vg13 cable_join(): the coil used on a cable.</summary>
    public void Join(Entity<VgCableCoilComponent> coil, Entity<VgCableComponent> cable, EntityUid user)
    {
        var xform = Transform(cable);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;
        if (cable.Comp.Heavy && !coil.Comp.Heavy)
        {
            _popup.PopupEntity(Loc.GetString("vg-cable-heavy-join"), user, user);
            return;
        }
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
        _laid.Add((cable, user, _timing.CurTime + ShockDelay));
    }

    /// <summary>Changes a cable's ends and has the power networks around it worked out again.</summary>
    public void SetEnds(Entity<VgCableComponent> cable, int d1, int d2)
    {
        cable.Comp.D1 = d1;
        cable.Comp.D2 = d2;
        Dirty(cable);

        // The power monitor's map draws the cable by its ends.
        var moved = new CableAnchorStateChangedEvent((cable.Owner, Transform(cable)));
        RaiseLocalEvent(cable, ref moved);

        if (!TryComp<NodeContainerComponent>(cable, out var container))
            return;
        foreach (var node in container.Nodes.Values)
        {
            if (node.NodeGroup is BaseNodeGroup group)
                _nodeGroup.QueueRemakeGroup(group);
            _nodeGroup.QueueReflood(node);
        }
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
