using System.Numerics;
using Content.Shared._VG.Random;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 space movement (code/game/atoms_movable.dm Process_Spacemove() and process_inertia(),
///     code/modules/mob/mob_movement.dm). Space tiles have no gravity, lattice and catwalks included. Without gravity a
///     step needs something to push off: a tile with gravity, lattice or a catwalk, or something dense and anchored,
///     all within a tile; or a working jetpack. Pushing off has a 5% chance to slip you on the way you last moved.
///     Every step sets the way you drift: on a tile without gravity you drift on a tile every 0.5 s until there's
///     something to stop yourself on. Off the grid, the drift carries on as a velocity at the same speed.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    /// <summary>
    ///     vg13 INERTIA_MOVEDELAY: a drift step every 5 deciseconds.
    /// </summary>
    public static readonly TimeSpan DriftDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>
    ///     vg13 Process_Spaceslipping(5).
    /// </summary>
    private const float SpaceSlipChance = 0.05f;

    private const int SaltSpaceSlip = 0x7112;

    private static readonly Robust.Shared.Prototypes.EntProtoId Catwalk = "Catwalk";

    private readonly HashSet<EntityUid> _pushOff = new();

    /// <summary>
    ///     VG hook in <see cref="SharedGravitySystem"/>: a vg mob on a space tile (no tile, lattice) is weightless, as
    ///     vg13's space turfs have no gravity. Only after nothing else (magboots) has decided.
    /// </summary>
    public bool OnSpaceTile(EntityUid uid, TransformComponent? xform = null)
    {
        if (!_enabled || !HasComp<VgTileMoverComponent>(uid) || !Resolve(uid, ref xform, false) ||
            xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return false;
        }

        return IsSpaceTile((gridUid, grid), _map.LocalToTile(gridUid, grid, xform.Coordinates));
    }

    private bool IsSpaceTile(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
            return true;

        return _tileDefs[tileRef.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: true };
    }

    /// <summary>
    ///     vg13 Process_Spacemove(): whether there's anything to push off (or a jetpack to fly with).
    /// </summary>
    public bool CanPushOff(EntityUid uid)
    {
        if (Restrained(uid))
            return false;

        if (HasComp<JetpackUserComponent>(uid))
            return true;

        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var gridHasGravity = TryComp<GravityComponent>(gridUid, out var gravity) && gravity.Enabled;

        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var tile = here + new Vector2i(x, y);
                if (!_map.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                    continue;

                // A tile with gravity next to you (not your own: vg13's orange()), or lattice anywhere in reach.
                var space = _tileDefs[tileRef.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: true };
                if (!space && gridHasGravity && (x != 0 || y != 0) || space)
                    return true;
            }
        }

        // Catwalks, and anything dense and anchored, within a tile.
        _pushOff.Clear();
        _lookup.GetEntitiesInRange(uid, 1.5f, _pushOff, LookupFlags.Static | LookupFlags.Sundries);
        foreach (var other in _pushOff)
        {
            if (other == uid)
                continue;

            if (MetaData(other).EntityPrototype?.ID == Catwalk.Id)
                return true;

            if (Transform(other).Anchored && TryComp<PhysicsComponent>(other, out var body) && body.Hard && body.CanCollide)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 client/Move() without gravity: a step only if there's something to push off, and pushing off may slip.
    ///     Returns the direction to step, or null to stay put.
    /// </summary>
    private Direction? SpaceStep(EntityUid uid, VgTileMoverComponent tile, Direction wanted)
    {
        if (!CanPushOff(uid))
            return null;

        // Slipping: 5%, not on a catwalk, not for the unconscious.
        if (tile.LastMove != Direction.Invalid && !_mobState.IsIncapacitated(uid) && !OnCatwalk(uid))
        {
            var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(uid).Id, 0, SaltSpaceSlip);
            if (random.NextDouble() < SpaceSlipChance)
            {
                _vgPopup.Self(uid, Loc.GetString("vg-space-slipped"), uid);
                return tile.LastMove;
            }
        }

        return wanted;
    }

    private bool OnCatwalk(EntityUid uid)
    {
        _pushOff.Clear();
        _lookup.GetEntitiesInRange(uid, 0.4f, _pushOff, LookupFlags.Static | LookupFlags.Sundries);
        foreach (var other in _pushOff)
        {
            if (MetaData(other).EntityPrototype?.ID == Catwalk.Id)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 Move()'s set_inertia() and Entered()'s inertial_drift(): after a step, the way it went is the way it
    ///     drifts, if the new tile has no gravity and there's nothing to stop on. Stepping off the grid drifts on as a
    ///     velocity.
    /// </summary>
    private void AfterStep(EntityUid uid, Direction dir)
    {
        if (!TryComp<VgTileMoverComponent>(uid, out var tile))
            return;

        tile.LastMove = dir;
        _gravity.RefreshWeightless(uid);

        var xform = Transform(uid);
        if (xform.GridUid == null || xform.ParentUid != xform.GridUid)
        {
            // Off the grid: SS14 physics carries it on at vg13's drift speed.
            tile.DriftDir = Direction.Invalid;
            Dirty(uid, tile);
            if (TryComp<PhysicsComponent>(uid, out var body) && _gravity.IsWeightless(uid))
                _physics.SetLinearVelocity(uid, dir.ToVec() / (float) DriftDelay.TotalSeconds, body: body);
            return;
        }

        var drifting = _gravity.IsWeightless(uid) && !CanPushOff(uid);
        tile.DriftDir = drifting ? dir : Direction.Invalid;
        tile.NextDrift = _timing.CurTime + DriftDelay;
        Dirty(uid, tile);
    }

    /// <summary>
    ///     vg13 process_inertia(): drift steps. Server-side; the client sees them glide in.
    /// </summary>
    private void UpdateDrift()
    {
        if (_net.IsClient || !_enabled)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgTileMoverComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var tile, out var xform))
        {
            if (tile.DriftDir == Direction.Invalid || now < tile.NextDrift)
                continue;

            var dir = tile.DriftDir;
            tile.DriftDir = Direction.Invalid;
            Dirty(uid, tile);

            // vg13 can_apply_inertia(): not anchored, not held by someone pulling it.
            if (!Handles(uid, xform) || xform.Anchored || !_gravity.IsWeightless(uid) || CanPushOff(uid) ||
                TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            {
                continue;
            }

            Step(uid, dir, DriftDelay);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateDrift();
    }
}
