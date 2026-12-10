using Content.Shared.Throwing;
using System.Linq;
using System.Numerics;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Random;
using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Tag;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 tile movement (code/modules/mob/mob_movement.dm client/Move(), code/game/atoms_movable.dm Move(),
///     code/modules/mob/living/living.dm Move() and to_bump()). A mob moves a whole tile per step, at once, and waits its
///     movement delay before the next; the client draws it gliding there over that delay. Diagonal steps are two
///     cardinal ones. What blocks a step is vg13's per-tile density: anything hard on the tile (or on the edge between
///     the tiles, like a directional window) that the mover would collide with. Bumping a door opens it; bumping a mob
///     swaps places on help intent or pushes it; bumping a loose object pushes it. What you pull steps into the tile you
///     left.
/// </summary>
/// <remarks>
///     Called from a <c>// VG</c> hook in <c>SharedMoverController.HandleMobMovement</c>. Steps happen on the server only:
///     nothing spatial is predicted, and the client only turns its mob at once and draws the server's slides. Without
///     gravity, vg13's space movement (VgTileMovementSystem.Space.cs). Mobs off a grid move as SS14
///     mobs do.
/// </remarks>
public sealed partial class VgTileMovementSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private Content.Shared._VG.Species.VgSpeciesSystem _species = default!;
    [Dependency] private Content.Shared.Gravity.SharedGravitySystem _gravity = default!;
    [Dependency] private Robust.Shared.Map.ITileDefinitionManager _tileDefs = default!;
    [Dependency] private Robust.Shared.Player.ISharedPlayerManager _player = default!;
    [Dependency] private Robust.Shared.Configuration.INetConfigurationManager _netConfig = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private Content.Shared._VG.Popups.VgPopupSystem _vgPopup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgCombatSystem _combat = default!;

    /// <summary>
    ///     vg13 config TICKLAG: delays and glides last a whole number of world ticks.
    /// </summary>
    public static readonly TimeSpan TickLag = TimeSpan.FromSeconds(0.033);

    /// <summary>
    ///     vg13 PUSH_SWAP_GLIDE_DELAY: swapping places and being pushed glide over 2 deciseconds.
    /// </summary>
    private static readonly TimeSpan PushSwapGlide = TimeSpan.FromSeconds(0.2);

    private static readonly EntProtoId RiotShield = "RiotShield";
    private static readonly EntProtoId Rollerbed = "RollerBed";

    /// <summary>
    ///     vg13 rolls for pushing someone past their bulk, or past a riot shield.
    /// </summary>
    private const int SaltPush = 0x7111;

    private bool _enabled;
    private bool _tileThrows;

    /// <summary>
    ///     Set by the client's VgStepPredictionSystem from <c>vg.step_prediction</c>: the client runs its own mob's step
    ///     checks and raises <see cref="VgStepPredictedEvent"/>.
    /// </summary>
    public bool PredictLocalSteps;
    private readonly HashSet<EntityUid> _candidates = new();

    /// <summary>Set while <see cref="Blocks"/> asks whether something would collide, so it gets the real answer.</summary>
    private bool _densityCheck;
    private readonly HashSet<EntityUid> _pullingActive = new();

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, VgCCVars.TileMovement, value => _enabled = value, true);
        Subs.CVar(_cfg, VgCCVars.TileThrows, value => _tileThrows = value, true);
        SubscribeLocalEvent<MobMoverComponent, MapInitEvent>(OnMobMapInit);
        SubscribeLocalEvent<Content.Shared.Vehicle.Components.VehicleComponent, MapInitEvent>(OnVehicleMapInit);
        SubscribeLocalEvent<PullableComponent, PullStartedMessage>(OnPullStarted);
        SubscribeLocalEvent<VgTileMoverComponent, AttemptMobCollideEvent>(OnMobCollide);
        SubscribeLocalEvent<VgTileMoverComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<VgTileMoverComponent, AttemptMobTargetCollideEvent>(OnMobTargetCollide);
        InitializeCrawl();
        InitializeRide();
    }

    /// <summary>
    ///     SS14's soft mob collision pushes overlapping mobs apart with a velocity. vg13 has none: mobs block, swap or
    ///     push a whole tile at a time (and a neck grab holds the victim on the grabber's own tile).
    /// </summary>
    private void OnMobCollide(Entity<VgTileMoverComponent> ent, ref AttemptMobCollideEvent args)
    {
        if (Handles(ent))
            args.Cancelled = true;
    }

    /// <summary>
    ///     vg13 density is per tile: what's in the way stops a step (<see cref="Blocker"/>) and never shoves. A mob on a
    ///     tile's centre touches a border object on its own tile (a directional window's inner face is 0.36 from the
    ///     centre, the mob 0.35 round), and physics would push it off the centre, so anchored things don't push tile
    ///     movers.
    /// </summary>
    private void OnPreventCollide(Entity<VgTileMoverComponent> ent, ref PreventCollideEvent args)
    {
        if (_densityCheck || args.Cancelled || !args.OurFixture.Hard || !args.OtherFixture.Hard ||
            args.OtherBody.BodyType != BodyType.Static || !Handles(ent) ||
            // Flying under physics (thrown, blown by airflow or an explosion): walls and windows stop it.
            HasComp<ThrownItemComponent>(ent) || args.OurBody.LinearVelocity.LengthSquared() > PhysicsFlightSpeed * PhysicsFlightSpeed)
        {
            return;
        }

        args.Cancelled = true;
    }

    /// <summary>Faster than this, a tile mover is being moved by physics, not stepping (steps have no velocity).</summary>
    private const float PhysicsFlightSpeed = 0.5f;

    private void OnMobTargetCollide(Entity<VgTileMoverComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        if (Handles(ent))
            args.Cancelled = true;
    }

    private void OnMobMapInit(Entity<MobMoverComponent> ent, ref MapInitEvent args)
    {
        EnsureComp<VgTileMoverComponent>(ent);
        EnsureComp<VgGlideComponent>(ent);

        // Steps move the body without a velocity, so it would fall asleep and stop noticing what it touches (a table
        // it climbed onto, a trap it stepped on). Mobs stay awake.
        if (TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetSleepingAllowed(ent, body, false);
    }

    private void OnPullStarted(Entity<PullableComponent> ent, ref PullStartedMessage args)
    {
        // What a tile mover pulls steps after it, so it glides too. PullingSystem raises this at the puller and the
        // pulled only, not as a broadcast. The server adds it; it's networked.
        if (_net.IsServer && args.PulledUid == ent.Owner && HasComp<VgTileMoverComponent>(args.PullerUid))
            EnsureComp<VgGlideComponent>(ent);
    }

    /// <summary>
    ///     Whether this mob moves the vg13 way right now, rather than as an SS14 mob.
    /// </summary>
    public bool Handles(EntityUid uid, TransformComponent? xform = null)
    {
        if (!_enabled || !HasComp<VgTileMoverComponent>(uid) || !Resolve(uid, ref xform, false))
            return false;

        // On a grid, or in open space (vg13 space is tiles too: VgTileMovementSystem.Space.cs).
        return xform.GridUid is { } grid ? xform.ParentUid == grid : xform.MapUid is { } map && xform.ParentUid == map;
    }

    /// <summary>
    ///     Whether a tile mover stands on the tile of <paramref name="target"/>: as close as it can get, since it only
    ///     ever stops on tile centres (NPC steering counts it as there).
    /// </summary>
    public bool OnSameTile(EntityUid uid, EntityCoordinates target)
    {
        var xform = Transform(uid);
        if (!Handles(uid, xform) || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        if (_transform.GetGrid(target) != gridUid)
            return false;

        return _map.LocalToTile(gridUid, grid, xform.Coordinates) == _map.TileIndicesFor((gridUid, grid), target);
    }

    /// <summary>
    ///     vg13 client/Move(): handles a mob's movement input for the tick. Returns false to leave the mob to SS14's
    ///     movement.
    /// </summary>
    public bool TryHandle(EntityUid uid, EntityUid physicsUid, TransformComponent xform, Vector2 walk, Vector2 sprint, bool weightless)
    {
        if (uid != physicsUid || !Handles(uid, xform) || !TryComp<VgTileMoverComponent>(uid, out var tile))
            return false;

        // From here it's ours: input makes no SS14 velocity. Client frames between ticks don't step either. The
        // server steps (and turns the mob), and the client draws it gliding. With own-step prediction the client
        // goes through the same checks for its own mob, once a tick, to tell VgStepPredictionSystem about a step the
        // server will make on this same tick (it applies input on the tick it's stamped with); it moves nothing.
        if (!_timing.InSimulation)
            return true;
        var predicting = _net.IsClient;
        if (predicting && (!PredictLocalSteps || !_timing.IsFirstTimePredicted || _player.LocalEntity != uid))
            return true;

        // A step needs a direction key held, or a whole tick's input (NPC steering). What's left of a key let go of
        // partway through the tick isn't a step: SS14 makes a few pixels of it, here it would be a whole tile (and the
        // client stamps its input ahead, so a key let go of just before getting out of a chair arrives just after).
        var mover = CompOrNull<InputMoverComponent>(uid);
        var held = mover?.HeldMoveButtons & MoveButtons.AnyDirection ?? MoveButtons.None;
        var pressed = held & ~tile.HeldKeys;
        OrderKeys(tile, held, pressed);
        tile.HeldKeys = held;

        // Input buffering: a key pressed while the mob can't step yet is the next step, even if it's let go of before
        // then (a tap during the move delay isn't lost, whatever else is held). Only new presses: a key held all along
        // and let go of stops the mob.
        var waiting = _timing.CurTime < tile.NextMove || predicting && _timing.CurTime < tile.PredictedNextMove;
        if (waiting && pressed != MoveButtons.None)
        {
            tile.BufferedKeys = Newest(pressed);
            tile.BufferedAt = _timing.CurTime;
        }
        if (tile.BufferedKeys != MoveButtons.None && _timing.CurTime - tile.BufferedAt > InputBuffer)
            tile.BufferedKeys = MoveButtons.None;

        var stepKey = tile.BufferedKeys != MoveButtons.None
            ? tile.BufferedKeys
            : tile.KeyOrder.Count > 0 ? tile.KeyOrder[^1] : MoveButtons.None;

        Vector2 input;
        if (stepKey != MoveButtons.None)
        {
            // vg13 client/Move(): the keys make one direction, and then process_confused() may turn it.
            var ev = new Content.Shared._VG.Status.VgMoveDirectionEvent(KeyDirection(uid, tile, held | stepKey, pressed, stepKey), Vector2.Zero);
            RaiseLocalEvent(uid, ref ev);
            input = ev.Walk;
        }
        else if (mover?.LastInputSubTick == ushort.MaxValue)
            input = walk + sprint;
        else
            input = Vector2.Zero;

        if (input.LengthSquared() < 0.0001f)
            return true;

        // vg13 update_canmove(): on the floor you don't walk; a human crawls by clicking (TryCrawl).
        if (LyingDown(uid))
            return true;

        // SS14 input is relative to the view; turn it into the directions of the tiles being stepped on (the grid's,
        // or in open space those carried on from the last grid).
        var world = mover != null ? EntityManager.System<SharedMoverController>().GetParentGridAngle(mover).RotateVec(input) : input;
        var frameRotation = xform.GridUid is { } onGrid && xform.ParentUid == onGrid
            ? _transform.GetWorldRotation(onGrid)
            : SpaceFrame(uid).Rotation;
        var dir = (-frameRotation).RotateVec(world).GetDir();

        if (waiting)
            return true;
        tile.BufferedKeys = MoveButtons.None;

        // Vehicles, office chairs and space are the server's alone.
        if (predicting && (HasComp<VgVehicleComponent>(uid) || HasComp<VgOfficeChairComponent>(uid) || HasComp<Content.Shared._VG.Robotics.VgMechComponent>(uid) || weightless))
            return true;

        if (HasComp<Content.Shared._VG.Robotics.VgMechComponent>(uid))
        {
            MechMove(uid, tile, dir, weightless);
            return true;
        }

        var running = mover != null && stepKey != MoveButtons.None ? mover.Sprinting : sprint.LengthSquared() > walk.LengthSquared();
        var delay = TryComp<VgVehicleComponent>(uid, out var vgVehicle) ? VehicleDelay(uid, vgVehicle) : Delay(uid, running);
        if (delay == null)
            return true;
        if (HasComp<VgOfficeChairComponent>(uid))
        {
            OfficeChairMove(uid, tile, xform, dir, weightless);
            return true;
        }

        if (weightless && !HasComp<Content.Shared.Mobs.Components.MobStateComponent>(uid))
        {
            // vg13 objects (vehicles) push off like mobs, but don't slip.
            if (!CanPushOff(uid))
                return true;
        }
        else if (weightless)
        {
            // vg13 Process_Spacemove(): nothing to push off, no step (and drifting carries on).
            if (SpaceStep(uid, tile, dir) is not { } spaceDir)
                return true;
            dir = spaceDir;
        }

        if (predicting)
        {
            tile.PredictedNextMove = _timing.CurTime + (Stumbles(uid, tile, delay.Value) ? StumbleDelay : delay.Value);
            tile.LastMovement = _timing.CurTime;
            var predicted = new VgStepPredictedEvent(dir, delay.Value);
            RaiseLocalEvent(uid, ref predicted);
            return true;
        }

        tile.NextMove = _timing.CurTime + delay.Value;
        if (Stumbles(uid, tile, delay.Value))
            tile.NextMove = _timing.CurTime + StumbleDelay;
        tile.LastMovement = _timing.CurTime;
        Dirty(uid, tile);

        // Walking off breaks a pull or passive grab on you, a key already held included (an aggressive grab or worse
        // stops you walking at all).
        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller != null && _blocker.CanMove(uid))
            _pulling.TryStopPull(uid, pullable, uid);

        tile.Running = running;
        Step(uid, dir, delay.Value);
        tile.Running = false;
        return true;
    }

    /// <summary>
    ///     The held movement keys as one direction (still relative to the view): the key pressed last, so tapping a
    ///     turn while walking always turns. vg13's client/MoveKey() lets north or south win over east or west whichever
    ///     came last (it keeps the lowest direction bit), which made a turn tapped while walking north or south do
    ///     nothing; changed for feel (the user, 2026-12-04). Ghosts (CAN_MOVE_DIAGONALLY) still go diagonally.
    /// </summary>
    private Vector2 KeyDirection(EntityUid uid, VgTileMoverComponent tile, MoveButtons held, MoveButtons pressed, MoveButtons stepKey)
    {
        if (HasComp<Content.Shared.Ghost.Components.GhostComponent>(uid))
        {
            var vertical = Pick(held, pressed, MoveButtons.Up, MoveButtons.Down, ref tile.LastVertical);
            var horizontal = Pick(held, pressed, MoveButtons.Right, MoveButtons.Left, ref tile.LastHorizontal);
            return new Vector2(horizontal, vertical);
        }

        return stepKey switch
        {
            MoveButtons.Up => new Vector2(0, 1),
            MoveButtons.Down => new Vector2(0, -1),
            MoveButtons.Right => new Vector2(1, 0),
            MoveButtons.Left => new Vector2(-1, 0),
            _ => Vector2.Zero,
        };
    }

    /// <summary>
    ///     Keeps <see cref="VgTileMoverComponent.KeyOrder"/>: drops keys let go of, adds keys pressed.
    /// </summary>
    private static void OrderKeys(VgTileMoverComponent tile, MoveButtons held, MoveButtons pressed)
    {
        tile.KeyOrder.RemoveAll(k => (held & k) == 0);
        foreach (var key in PressOrder)
        {
            if ((pressed & key) != 0 && !tile.KeyOrder.Contains(key))
                tile.KeyOrder.Add(key);
        }
    }

    /// <summary>
    ///     Keys pressed on the same tick go in this order, so of those north or south ends up last, as in vg13.
    /// </summary>
    private static readonly MoveButtons[] PressOrder = { MoveButtons.Left, MoveButtons.Right, MoveButtons.Down, MoveButtons.Up };

    private static MoveButtons Newest(MoveButtons pressed)
    {
        for (var i = PressOrder.Length - 1; i >= 0; i--)
        {
            if ((pressed & PressOrder[i]) != 0)
                return PressOrder[i];
        }

        return MoveButtons.None;
    }

    /// <summary>
    ///     +1, -1 or 0 along one axis: the held key, or of both, the newer.
    /// </summary>
    private static int Pick(MoveButtons held, MoveButtons pressed, MoveButtons plus, MoveButtons minus, ref int last)
    {
        var hasPlus = (held & plus) != 0;
        var hasMinus = (held & minus) != 0;
        if ((pressed & plus) != 0 && (pressed & minus) == 0)
            last = 1;
        else if ((pressed & minus) != 0 && (pressed & plus) == 0)
            last = -1;

        if (hasPlus && hasMinus)
            return last;

        return hasPlus ? 1 : hasMinus ? -1 : 0;
    }

    /// <summary>
    ///     vg13 movement_delay(), from the mob's SS14 speed (which vg mobs get from vg13's delay), rounded up to whole
    ///     world ticks as vg13's move_delayer does.
    /// </summary>
    public TimeSpan? Delay(EntityUid uid, bool running)
    {
        var speed = running
            ? CompOrNull<MovementSpeedModifierComponent>(uid)?.CurrentSprintSpeed ?? MovementSpeedModifierComponent.DefaultBaseSprintSpeed
            : CompOrNull<MovementSpeedModifierComponent>(uid)?.CurrentWalkSpeed ?? MovementSpeedModifierComponent.DefaultBaseWalkSpeed;

        if (speed <= 0.01f)
            return null;

        return Quantize(TimeSpan.FromSeconds(1 / speed * TurfSlowdown(uid)));
    }

    private readonly HashSet<EntityUid> _slowing = new();

    /// <summary>
    ///     vg13 /turf/proc/adjust_slowdown(): the slowdown_modifier of everything on the turf the mob stands on,
    ///     multiplied together (glue on the floor is 4).
    /// </summary>
    public float TurfSlowdown(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return 1f;

        _slowing.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, _map.LocalToTile(gridUid, grid, xform.Coordinates), _slowing, gridComp: grid);
        var mult = 1f;
        foreach (var other in _slowing)
        {
            if (TryComp<VgSlowdownModifierComponent>(other, out var slow))
                mult *= slow.Modifier;
        }

        return mult;
    }

    /// <summary>
    ///     Rounds up to whole vg13 world ticks (<see cref="TickLag"/>), as vg13's delays are, then to whole server ticks
    ///     (60 a second, so one vg13 tick is two): a step lasts exactly as many ticks as its glide, so back-to-back
    ///     slides join up with no gap.
    /// </summary>
    private TimeSpan Quantize(TimeSpan time)
    {
        var vgTicks = Math.Max(1, Math.Ceiling(time.TotalSeconds / TickLag.TotalSeconds - 0.0001));
        var period = _timing.TickPeriod;
        var ticks = Math.Max(1, Math.Ceiling(vgTicks * TickLag.TotalSeconds / period.TotalSeconds - 0.0001));
        return period * ticks;
    }

    /// <summary>
    ///     vg13 step(): a move in a direction, diagonals split into two cardinal steps as vg13's Move() does (north or
    ///     south first; if that's blocked, east or west first).
    /// </summary>
    public bool Step(EntityUid uid, Direction dir, TimeSpan glide)
    {
        return Step(uid, dir, glide, fromPull: false);
    }

    private bool Step(EntityUid uid, Direction dir, TimeSpan glide, bool fromPull)
    {
        // Steps (and what they bump, push, swap or pull) happen on the server only.
        if (!MovesHere(uid))
            return false;

        bool moved;
        if (dir is not (Direction.NorthEast or Direction.NorthWest or Direction.SouthEast or Direction.SouthWest))
        {
            moved = StepCardinal(uid, dir, glide, fromPull: fromPull);
        }
        else
        {
            var vertical = dir is Direction.NorthEast or Direction.NorthWest ? Direction.North : Direction.South;
            var horizontal = dir is Direction.NorthEast or Direction.SouthEast ? Direction.East : Direction.West;

            moved = StepCardinal(uid, vertical, glide, fromPull: fromPull)
                ? StepCardinal(uid, horizontal, glide, fromPull: fromPull)
                : StepCardinal(uid, horizontal, glide, fromPull: fromPull) &&
                  StepCardinal(uid, vertical, glide, fromPull: fromPull);
        }

        if (moved)
            AfterStep(uid, dir);
        return moved;
    }

    /// <summary>
    ///     BYOND Move() a tile in a cardinal direction: blocked by vg13 density (bumping what blocks), or onto the new
    ///     tile, pulling what it pulls after it.
    /// </summary>
    private bool StepCardinal(EntityUid uid, Direction dir, TimeSpan glide, EntityUid? ignore = null, bool fromPull = false)
    {
        var xform = Transform(uid);
        if (xform.GridUid == null && xform.MapUid is { } mapUid && xform.ParentUid == mapUid)
            return StepInSpace(uid, xform, dir, glide, ignore);

        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var from = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var to = from + dir.ToIntVec();

        // Open space beyond carries on this grid's tiles.
        if (TryComp<VgTileMoverComponent>(uid, out var mover) && mover.SpaceGrid != gridUid)
        {
            mover.SpaceGrid = gridUid;
            Dirty(uid, mover);
        }

        // BYOND turns you to face the way you tried to go, whether or not you got there.
        Face(uid, xform, dir);

        // The edge of a z-level: the world ends (vg13 would send you to another z-level).
        if (HasComp<VgZLevelComponent>(gridUid) && (!_map.TryGetTileRef(gridUid, grid, to, out var toRef) || toRef.Tile.IsEmpty))
            return false;

        if (Blocker(uid, (gridUid, grid), from, to, ignore) is { } blocker)
        {
            Bump(uid, blocker, dir);
            return false;
        }

        MoveTo(uid, (gridUid, grid), to, glide);
        if (!fromPull)
            CheckPulled(uid, (gridUid, grid), to);
        PullAfter(uid, (gridUid, grid), from, glide);
        return true;
    }

    /// <summary>
    ///     vg13 /mob/proc/directionface() (northface, southface, eastface, westface): what the mob is buckled to may
    ///     take it (relayface(): a chair turns); otherwise a mob that could step (canface()) turns to face that way,
    ///     which costs it a move delay on top of what it's waiting out. Server-side.
    /// </summary>
    public bool DirectionFace(EntityUid uid, Direction dir)
    {
        if (_net.IsClient)
            return false;

        if (TryComp<Content.Shared.Buckle.Components.BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } strap)
        {
            var relay = new VgRelayFaceEvent(uid, dir);
            RaiseLocalEvent(strap, ref relay);
            if (relay.Handled)
                return true;
        }

        // vg13 canface(): canmove, not in the middle of a step, the move delay over, and not dead.
        if (!TryComp<VgTileMoverComponent>(uid, out var tile) || !CanMove(uid) || _mobState.IsDead(uid) ||
            _timing.CurTime < tile.NextMove)
        {
            return false;
        }

        Face(uid, Transform(uid), dir);
        // vg13: delayNextMove(movement_delay(), additive = 1).
        var running = !TryComp<InputMoverComponent>(uid, out var mover) || mover.Sprinting;
        if (Delay(uid, running) is { } delay)
        {
            tile.NextMove = _timing.CurTime + delay;
            Dirty(uid, tile);
        }

        return true;
    }

    private void Face(EntityUid uid, TransformComponent xform, Direction dir)
    {
        if (!HasComp<VgTileMoverComponent>(uid) || !MovesHere(uid))
            return;

        _transform.SetLocalRotation(uid, dir.ToVec().ToWorldAngle(), xform);
    }

    /// <summary>
    ///     Puts the thing on the tile's centre at once, and starts it gliding there from where it's drawn.
    /// </summary>
    private void MoveTo(EntityUid uid, Entity<MapGridComponent> grid, Vector2i to, TimeSpan glide)
    {
        if (!MovesHere(uid))
            return;

        var xform = Transform(uid);
        var drawn = DrawnWorld(uid, xform);
        var target = _map.TileCenterToVector(grid, to);

        _transform.SetLocalPosition(uid, target, xform);
        // Keep its contacts up to date (climbing, step triggers): a body that never gets a velocity falls asleep.
        if (TryComp<PhysicsComponent>(uid, out var body))
            _physics.WakeBody(uid, body: body);

        GlideFromWorld(uid, xform, drawn, glide);
    }

    /// <summary>
    ///     Where the thing is drawn now, in the world: its position plus what's left of its slide.
    /// </summary>
    private Vector2 DrawnWorld(EntityUid uid, TransformComponent xform)
    {
        return _transform.GetWorldPosition(xform) +
               _transform.GetWorldRotation(xform.ParentUid).RotateVec(GlideOffset(uid, _timing.CurTime));
    }

    /// <summary>
    ///     vg13 forceMove(): puts the thing at <paramref name="to"/> whatever is in the way, gliding there over
    ///     <paramref name="glide"/> (it needs a <see cref="VgGlideComponent"/> to glide). Server-side.
    /// </summary>
    public void Slide(EntityUid uid, EntityCoordinates to, TimeSpan glide)
    {
        if (!MovesHere(uid))
            return;

        var xform = Transform(uid);
        var drawn = DrawnWorld(uid, xform);
        _transform.SetCoordinates(uid, xform, to);
        GlideFromWorld(uid, xform, drawn, glide);
    }

    /// <summary>
    ///     Starts a slide to where the thing now is from <paramref name="drawnWorld"/>. A step off a grid (or onto one)
    ///     changes its parent: the offset is worked out in the world and turned into the new parent's directions, or a
    ///     step off a turned station would start sideways.
    /// </summary>
    private void GlideFromWorld(EntityUid uid, TransformComponent xform, Vector2 drawnWorld, TimeSpan glide)
    {
        var offset = drawnWorld - _transform.GetWorldPosition(xform);
        SetGlide(uid, xform, (-_transform.GetWorldRotation(xform.ParentUid)).RotateVec(offset), glide);
    }

    /// <summary>
    ///     Starts a slide to where the thing now is, from <paramref name="offset"/> away (in its parent's coordinates).
    /// </summary>
    private void SetGlide(EntityUid uid, TransformComponent xform, Vector2 offset, TimeSpan glide)
    {
        if (!TryComp<VgGlideComponent>(uid, out var comp))
            return;

        comp.To = xform.LocalPosition;
        comp.Parent = xform.ParentUid;
        comp.Offset = offset;
        comp.Start = _timing.CurTime;
        comp.Duration = glide;
        Dirty(uid, comp);
    }

    /// <summary>
    ///     Whether this client must leave something <paramref name="actor"/> does to the map (dropping, placing on a
    ///     table, pulling, buckling) to the server: true on the client, for a vg13 mob. Nothing spatial is predicted
    ///     (docs/_VG/port-decisions.md). Applying server state isn't held back.
    /// </summary>
    public bool ServerOnly(EntityUid? actor)
    {
        return _net.IsClient && !_timing.ApplyingState && actor is { } a && HasComp<VgTileMoverComponent>(a);
    }

    /// <summary>
    ///     Who the server should leave out of a sound or popup as having predicted it: nobody, for a vg13 mob, whose
    ///     client leaves what <see cref="ServerOnly"/> covers to the server.
    /// </summary>
    public EntityUid? PredictingUser(EntityUid? actor)
    {
        return actor is { } a && HasComp<VgTileMoverComponent>(a) ? null : actor;
    }

    /// <summary>
    ///     Whether this side moves things: only the server. Nothing spatial is predicted (docs/_VG/port-decisions.md): the
    ///     client draws what the server did, gliding, with everyone on one timeline.
    /// </summary>
    private bool MovesHere(EntityUid uid)
    {
        return !_net.IsClient;
    }

    /// <summary>
    ///     How far from where it really is the thing is drawn at <paramref name="time"/>, in its grid's coordinates.
    /// </summary>
    public Vector2 GlideOffset(EntityUid uid, TimeSpan time)
    {
        if (!TryComp<VgGlideComponent>(uid, out var glide) || glide.Duration <= TimeSpan.Zero)
            return Vector2.Zero;

        return GlideOffset(glide, glide.Start, time);
    }

    public static Vector2 GlideOffset(VgGlideComponent glide, TimeSpan start, TimeSpan time)
    {
        if (glide.Duration <= TimeSpan.Zero)
            return Vector2.Zero;

        var progress = (float) Math.Clamp((time - start) / glide.Duration, 0, 1);
        return glide.Offset * (1 - progress);
    }

    /// <summary>
    ///     vg13 last_moved: when the thing last changed tiles.
    /// </summary>
    private TimeSpan LastMoved(EntityUid uid)
    {
        return CompOrNull<VgGlideComponent>(uid)?.Start ?? TimeSpan.Zero;
    }

    #region Density

    /// <summary>
    ///     vg13 Enter()/Exit() between neighbouring tiles: the first thing in the way, if anything is. Something is in the
    ///     way if it is hard, would collide with the mover, and covers the destination tile's centre or the edge between
    ///     the tiles (border objects such as directional windows, on either tile). Things the mover is already inside
    ///     don't hold it. Of several, a border object is bumped first, as vg13's perform_bump() picks.
    /// </summary>
    public EntityUid? Blocker(EntityUid mover, Entity<MapGridComponent> grid, Vector2i from, Vector2i to, EntityUid? ignore = null,
        EntityUid? ignore2 = null, bool moverDense = true)
    {
        if (!TryComp<PhysicsComponent>(mover, out var moverBody) || !TryComp<FixturesComponent>(mover, out var moverFixtures))
            return null;

        var matrix = _transform.GetWorldMatrix(grid);
        var fromCentre = Vector2.Transform(_map.TileCenterToVector(grid, from), matrix);
        var toCentre = Vector2.Transform(_map.TileCenterToVector(grid, to), matrix);
        var edge = (fromCentre + toCentre) / 2;

        var ghost = HasComp<Content.Shared.Ghost.Components.GhostComponent>(mover);
        _candidates.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, to, _candidates, gridComp: grid.Comp);
        _lookup.GetLocalEntitiesIntersecting(grid, from, _candidates, gridComp: grid.Comp);

        EntityUid? blocker = null;
        foreach (var other in _candidates)
        {
            if (other == mover || other == ignore || other == ignore2)
                continue;

            // vg13 mobs are dense standing up and not lying down. SS14 mobs only push each other softly, so this
            // isn't in their fixtures. Ghosts are incorporeal, as vg13 observers are: mobs don't stop them.
            // vg13 /mob/Cross(): something that isn't dense itself (a thrown item) isn't stopped by them. An office
            // chair moves by tiles too but isn't dense (vg13 /obj/structure/bed/chair/office): walked through, not
            // pushed along.
            if (!ghost && moverDense && DenseMover(other) && !_standing.IsDown(other) &&
                _map.LocalToTile(grid, grid.Comp, Transform(other).Coordinates) == to)
            {
                blocker ??= other;
                continue;
            }

            if (Blocks((mover, moverBody, moverFixtures), other, fromCentre, toCentre, edge) is not { } border)
                continue;

            blocker = other;
            if (border)
                break;
        }

        return blocker;
    }

    /// <summary>
    ///     vg13 density of something that moves by tiles: mobs and vehicles are dense, office chairs aren't.
    /// </summary>
    private bool DenseMover(EntityUid uid)
    {
        return HasComp<VgTileMoverComponent>(uid) && !HasComp<VgOfficeChairComponent>(uid);
    }

    /// <summary>
    ///     Whether <paramref name="other"/> holds the mover back on this step: null if not, otherwise whether it's a
    ///     border object (on the edge, not filling the tile).
    /// </summary>
    /// <summary>How far in from a tile edge, as a fraction of a tile, a border object is looked for.</summary>
    private const float BorderProbe = 0.06f;

    private bool? Blocks(Entity<PhysicsComponent, FixturesComponent> mover, EntityUid other, Vector2 fromCentre, Vector2 toCentre, Vector2 edge)
    {
        if (!TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide || !body.Hard ||
            (body.CollisionLayer & MoverMask(mover, mover.Comp1.CollisionMask)) == 0 && (body.CollisionMask & mover.Comp1.CollisionLayer) == 0 ||
            !TryComp<FixturesComponent>(other, out var fixtures))
        {
            return null;
        }

        var xf = _physics.GetPhysicsTransform(other);
        var coversTo = false;
        var coversEdge = false;
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            if (Colliding(mover, (other, body, fixtures), fixture) is not { } moverFixture)
                continue;

            // Already inside it: it can't hold us here.
            if (_fixtures.TestPoint(fixture.Shape, xf, fromCentre))
                return null;

            var to = _fixtures.TestPoint(fixture.Shape, xf, toCentre);
            // A border object's fixture stops a hair short of the edge itself (0.36 to 0.49 from its tile's centre,
            // reaching the edge only with the shape's 0.01 radius), so a test of the exact edge point went either
            // way with rounding, by which way the thing was turned: some windoors and windows let you through. Test
            // just inside the edge on both tiles instead.
            var inward = (toCentre - fromCentre) * BorderProbe;
            var onEdge = _fixtures.TestPoint(fixture.Shape, xf, edge - inward) || _fixtures.TestPoint(fixture.Shape, xf, edge + inward);
            if (!to && !onEdge)
                continue;

            var ev = new PreventCollideEvent(other, mover, body, mover.Comp1, fixture, moverFixture);
            RaiseLocalEvent(other, ref ev);
            var ours = new PreventCollideEvent(mover, other, mover.Comp1, body, moverFixture, fixture);
            _densityCheck = true;
            RaiseLocalEvent(mover, ref ours);
            _densityCheck = false;
            if (ev.Cancelled || ours.Cancelled)
                continue;

            coversTo |= to;
            coversEdge |= onEdge;
        }

        if (!coversTo && !coversEdge)
            return null;

        return !coversTo;
    }

    /// <summary>
    ///     A hard fixture of the mover's that collides with <paramref name="fixture"/>, if any.
    /// </summary>
    private Fixture? Colliding(Entity<PhysicsComponent, FixturesComponent> mover, Entity<PhysicsComponent, FixturesComponent> other, Fixture fixture)
    {
        foreach (var (id, ours) in mover.Comp2.Fixtures)
        {
            if (ours.Hard && ((ours.CollisionLayer & fixture.CollisionMask) != 0 ||
                              (MoverMask(mover, id, ours.CollisionMask) & fixture.CollisionLayer) != 0))
                return ours;
        }

        return null;
    }

    /// <summary>
    ///     vg13's check in to_bump() that you aren't sharing your tile with something dense (standing on a table, say).
    /// </summary>
    private bool DenseUnder(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !TryComp<FixturesComponent>(uid, out var fixtures))
            return false;

        var centre = Vector2.Transform(_map.TileCenterToVector(grid, tile), _transform.GetWorldMatrix(grid));
        _candidates.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _candidates, gridComp: grid.Comp);
        foreach (var other in _candidates)
        {
            if (other == uid || !TryComp<PhysicsComponent>(other, out var otherBody) || !otherBody.CanCollide ||
                !otherBody.Hard || !TryComp<FixturesComponent>(other, out var otherFixtures))
            {
                continue;
            }

            var xf = _physics.GetPhysicsTransform(other);
            foreach (var fixture in otherFixtures.Fixtures.Values)
            {
                if (fixture.Hard && Colliding((uid, body, fixtures), (other, otherBody, otherFixtures), fixture) != null &&
                    _fixtures.TestPoint(fixture.Shape, xf, centre))
                {
                    return true;
                }
            }
        }

        return false;
    }

    #endregion

    #region Bumping

    /// <summary>
    ///     vg13 to_bump(): what happens when a step is blocked.
    /// </summary>
    private void Bump(EntityUid uid, EntityUid obstacle, Direction dir)
    {
        // vg13 Bumped() on what it ran into, whatever moved it.
        if (_net.IsServer)
        {
            var bumped = new VgBumpedEvent(uid);
            RaiseLocalEvent(obstacle, ref bumped);
            if (bumped.Handled)
                return;
        }

        // Only mobs bump things; something pushed or pulled just stops.
        if (!TryComp<VgTileMoverComponent>(uid, out var tile) || tile.Pushing)
            return;

        // vg13 carbon to_bump(): running into someone touches them, hands first (feet first if they're tiny); one side's
        // clothing is enough to keep pathogens from passing.
        if (_net.IsServer && HasComp<VgTileMoverComponent>(obstacle) && HasComp<Content.Shared.Mobs.Components.MobStateComponent>(obstacle))
        {
            var contact = new Content.Shared._VG.Disease.VgContactEvent(obstacle, Tiny(obstacle) ? Content.Shared._VG.Body.VgBodyParts.Feet : Content.Shared._VG.Body.VgBodyParts.Hands,
                Content.Shared._VG.Body.VgBodyParts.FullTorso, Bump: true);
            RaiseLocalEvent(uid, ref contact);
        }

        // vg13 to_bump(): a SIZE_TINY mob (a mouse, a roach) doesn't push anything or open doors by walking into them.
        if (Tiny(uid))
            return;

        // vg13 airlock Bumped(): try to open it.
        if (TryComp<DoorComponent>(obstacle, out var door))
        {
            if (door.BumpOpen && door.State is DoorState.Closed or DoorState.Denying && _tag.HasTag(uid, SharedDoorSystem.DoorBumpTag))
            {
                // server-only, so the bumper hears it too
                if (_door.TryOpen(obstacle, door, uid, predicted: false, quiet: door.State == DoorState.Denying))
                {
                    var opened = new VgDoorBumpOpenedEvent(uid);
                    RaiseLocalEvent(obstacle, ref opened);
                }
            }
            return;
        }

        // No pushing a rollerbed someone is pulling.
        if (PulledRollerbedPuller(obstacle) is { } rollerPuller)
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-rollerbed", ("target", rollerPuller), ("bed", obstacle)), uid, PopupType.Small);
            return;
        }

        tile.Pushing = true;
        try
        {
            if (HasComp<VgTileMoverComponent>(obstacle))
                BumpMob((uid, tile), obstacle, dir);
            else
                Push(uid, obstacle, dir);
        }
        finally
        {
            tile.Pushing = false;
        }
    }

    /// <summary>
    ///     vg13 /mob/living/to_bump() on a mob: swap places if you're both on help intent, otherwise push them.
    /// </summary>
    private void BumpMob(Entity<VgTileMoverComponent> ent, EntityUid other, Direction dir)
    {
        var uid = ent.Owner;
        var otherTile = Comp<VgTileMoverComponent>(other);

        // No pushing people pulling a rollerbed.
        if (TryComp<PullerComponent>(other, out var bedPuller) && bedPuller.Pulling is { } bed &&
            PulledRollerbedPuller(bed) == other)
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-rollerbed", ("target", other), ("bed", bed)), uid, PopupType.Small);
            return;
        }

        // No pushing prisoners, or people holding prisoners (whoever's leading them can still swap past their own).
        if (TryComp<PullableComponent>(other, out var pullable) && pullable.Puller is { } puller && puller != uid &&
            Restrained(other) && !Restrained(puller) && !_mobState.IsIncapacitated(puller))
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-restrained", ("target", other)), uid, PopupType.Small);
            return;
        }

        // vg13: tmob.pinned.len, someone pinned to a wall by what's stuck in them.
        if (HasComp<VgPinnedComponent>(other))
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-restrained", ("target", other)), uid, PopupType.Small);
            return;
        }

        if (TryComp<PullerComponent>(other, out var otherPuller) && otherPuller.Pulling is { } prisoner &&
            prisoner != uid && Restrained(prisoner) && !Restrained(other) && !_mobState.IsIncapacitated(other))
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-restraining", ("target", other), ("prisoner", prisoner)), uid, PopupType.Small);
            return;
        }

        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var gridEnt = new Entity<MapGridComponent>(gridUid, grid);
        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var now = _timing.CurTime;

        // Walking into someone you're grabbing swaps places with them rather than shoving them out of your grip.
        if (_grab.GetState(uid, other) != null)
        {
            if (CanMove(uid) && !DenseUnder(uid, gridEnt, here) &&
                now > ent.Comp.LastSwap && now > otherTile.LastSwap && now > LastMoved(other))
            {
                Swap(ent, (other, otherTile), gridEnt, here, dir);
            }

            return;
        }

        // People in handcuffs always swap, as if on help intent, so they stay with whoever's leading them.
        if ((Helpful(other) || Restrained(other)) && (Helpful(uid) || Restrained(uid)) &&
            (CanMove(other) || LedBy(other, uid)) && CanMove(uid) && !DenseUnder(uid, gridEnt, here) &&
            now > ent.Comp.LastSwap && now > otherTile.LastSwap && now > LastMoved(other))
        {
            Swap(ent, (other, otherTile), gridEnt, here, dir);
            return;
        }

        // vg13 rolls these with prob(); predicted, so seeded from the tick.
        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(uid).Id, GetNetEntity(other).Id, SaltPush);

        if (Bulky(other) && !Bulky(uid) && random.Next(100) < 40)
        {
            _vgPopup.Self(uid, Loc.GetString("vg-move-fat", ("target", other)), uid, PopupType.SmallCaution);
            return;
        }

        if (HoldingRiotShield(other) && random.Next(100) < 99)
            return;

        Push(uid, other, dir);
    }

    /// <summary>
    ///     vg13's "mutual brohugs all around": you step into their tile and they into yours, ignoring each other.
    /// </summary>
    private void Swap(Entity<VgTileMoverComponent> ent, Entity<VgTileMoverComponent> other, Entity<MapGridComponent> grid, Vector2i here, Direction dir)
    {
        var there = here + dir.ToIntVec();
        ent.Comp.LastSwap = _timing.CurTime;
        other.Comp.LastSwap = _timing.CurTime;
        Dirty(ent);
        Dirty(other);

        // A neck grab's victim is on their grabber's tile and goes along, so isn't in the way.
        if (Blocker(ent, grid, here, there, ignore: other, ignore2: NeckVictim(other)) != null)
            return;

        if (Blocker(other, grid, there, here, ignore: ent, ignore2: NeckVictim(ent)) != null)
            return;

        Face(ent, Transform(ent), dir);
        Face(other, Transform(other), dir.GetOpposite());
        MoveTo(ent, grid, there, PushSwapGlide);
        MoveTo(other, grid, here, PushSwapGlide);
        CheckPulled(ent, grid, there);
        CheckPulled(other, grid, here);
        PullAfter(ent, grid, here, PushSwapGlide);
        PullAfter(other, grid, there, PushSwapGlide);
    }

    private EntityUid? NeckVictim(EntityUid grabber)
    {
        return _grab.GetVictim(grabber, out var state) is { } victim && state >= VgGrabState.Neck ? victim : null;
    }

    /// <summary>
    ///     vg13 to_bump()'s push: something loose is shoved a tile along, if nothing's in its way and it hasn't already
    ///     moved this tick.
    /// </summary>
    private void Push(EntityUid uid, EntityUid obstacle, Direction dir)
    {
        var xform = Transform(obstacle);
        if (xform.Anchored || TryComp<PhysicsComponent>(obstacle, out var body) && body.BodyType == BodyType.Static)
            return;

        if (_timing.CurTime <= LastMoved(obstacle))
            return;

        // Pushed things are moved by the server; it gives them a glide the first time.
        if (!HasComp<VgGlideComponent>(obstacle))
        {
            if (!_net.IsServer)
                return;

            EnsureComp<VgGlideComponent>(obstacle);
        }

        StepCardinal(obstacle, dir, PushSwapGlide);
    }

    private bool Helpful(EntityUid uid)
    {
        // vg13 mobs start on help intent; ones without an intent (animals) stay on it.
        return (_combat.GetIntent(uid) ?? VgIntent.Help) == VgIntent.Help;
    }

    /// <summary>
    ///     vg13 restrained(): handcuffed.
    /// </summary>
    private bool Restrained(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffable) && _cuffable.IsCuffed((uid, cuffable));
    }

    /// <summary>
    ///     A standing prisoner <paramref name="leader"/> is pulling. SS14 stops them moving by themselves, but vg13 still
    ///     lets whoever's leading them swap places with them.
    /// </summary>
    private bool LedBy(EntityUid uid, EntityUid leader)
    {
        return Restrained(uid) && !_standing.IsDown(uid) &&
               TryComp<PullableComponent>(uid, out var pullable) && pullable.Puller == leader;
    }

    /// <summary>
    ///     vg13 canmove: not stunned, knocked down or otherwise unable to move.
    /// </summary>
    private bool CanMove(EntityUid uid)
    {
        return _blocker.CanMove(uid) && !_standing.IsDown(uid);
    }

    /// <summary>
    ///     vg13 client/Move()'s stumble: the second step waits 3 deciseconds.
    /// </summary>
    /// <summary>
    ///     How long a key pressed during the move delay is kept for the next step.
    /// </summary>
    private static readonly TimeSpan InputBuffer = TimeSpan.FromSeconds(0.4);

    private static readonly TimeSpan StumbleDelay = TimeSpan.FromSeconds(0.3);

    /// <summary>
    ///     vg13 client/Move(): with the stumble preference on, a mob that hasn't moved for half a second and moves
    ///     faster than 2 deciseconds a step waits 3 before its second step.
    /// </summary>
    private bool Stumbles(EntityUid uid, VgTileMoverComponent tile, TimeSpan delay)
    {
        if (delay >= TimeSpan.FromSeconds(0.2) || _timing.CurTime - tile.LastMovement <= TimeSpan.FromSeconds(0.5))
            return false;

        // The predicting client reads its own preference.
        if (_net.IsClient)
            return _cfg.GetCVar(VgCCVars.Stumble);

        return _player.TryGetSessionByEntity(uid, out var session) && _netConfig.GetClientCVar(session.Channel, VgCCVars.Stumble);
    }

    /// <summary>
    ///     vg13 M_FAT or an IS_BULKY species.
    /// </summary>
    private bool Bulky(EntityUid uid)
    {
        return TryComp<VgNutritionComponent>(uid, out var nutrition) && nutrition.Fat ||
               _species.Get(uid) is { Bulky: true };
    }

    /// <summary>
    ///     vg13 size &lt;= SIZE_TINY. SS14 marks its tiny mobs (mice, roaches, frogs, ...) with the small mob collision
    ///     mask, which lets them under tables.
    /// </summary>
    public bool Tiny(EntityUid uid)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures) || fixtures.Fixtures.Count == 0)
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && fixture.CollisionMask != (int) Content.Shared.Physics.CollisionGroup.SmallMobMask)
                return false;
        }

        return true;
    }

    /// <summary>
    ///     vg13 to_bump()'s rollerbed check: whoever is pulling this unfolded rollerbed, if they're free and awake.
    /// </summary>
    private EntityUid? PulledRollerbedPuller(EntityUid bed)
    {
        if (!TryComp<PullableComponent>(bed, out var pullable) || pullable.Puller is not { } puller ||
            TryComp<Content.Shared.Foldable.FoldableComponent>(bed, out var foldable) && foldable.IsFolded ||
            MetaData(bed).EntityPrototype is not { } proto ||
            proto.ID != Rollerbed.Id && !_proto.EnumerateParents<EntityPrototype>(proto.ID).Any(p => p.ID == Rollerbed.Id))
        {
            return null;
        }

        if (Restrained(puller) || _mobState.IsIncapacitated(puller))
            return null;

        return puller;
    }

    private bool HoldingRiotShield(EntityUid uid)
    {
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (MetaData(held).EntityPrototype is { } proto && proto.ID == RiotShield.Id)
                return true;
        }

        return false;
    }

    #endregion

    /// <summary>
    ///     vg13 /atom/movable/Move(): something pulled that ends up more than a tile from whoever's pulling it, other
    ///     than by being pulled, is let go.
    /// </summary>
    private void CheckPulled(EntityUid uid, Entity<MapGridComponent> grid, Vector2i to)
    {
        if (!TryComp<PullableComponent>(uid, out var pullable) || pullable.Puller is not { } puller)
            return;

        if (!Adjacent(puller, grid, to))
            StopPull(uid, pullable, null);
    }

    /// <summary>
    ///     Whether the thing is on this grid and on or next to the tile.
    /// </summary>
    private bool Adjacent(EntityUid uid, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var xform = Transform(uid);
        if (xform.ParentUid != grid.Owner)
            return false;

        var offset = _map.LocalToTile(grid, grid.Comp, xform.Coordinates) - tile;
        return Math.Abs(offset.X) <= 1 && Math.Abs(offset.Y) <= 1;
    }

    private void StopPull(EntityUid pulled, PullableComponent pullable, EntityUid? user)
    {
        if (!_timing.ApplyingState)
            _pulling.TryStopPull(pulled, pullable, user);
    }

    /// <summary>
    ///     vg13 /mob/living/Move(): once you've stepped, what you pull steps into the tile you left if it's no longer
    ///     next to you (or only diagonally), gliding as you do; a neck grab or tighter keeps the victim on your own tile.
    ///     Pulling something that's been anchored, that can't keep up, or from handcuffs lets go.
    /// </summary>
    private void PullAfter(EntityUid uid, Entity<MapGridComponent> grid, Vector2i left, TimeSpan glide)
    {
        if (!TryComp<PullerComponent>(uid, out var puller) || puller.Pulling is not { } pulled ||
            !TryComp<PullableComponent>(pulled, out var pullable))
        {
            return;
        }

        // Two things pulling each other would follow one another for ever.
        if (!_pullingActive.Add(uid))
            return;

        try
        {
            var pulledXform = Transform(pulled);
            if (pulledXform.Anchored || Restrained(uid) || pulledXform.ParentUid != grid.Owner)
            {
                StopPull(pulled, pullable, uid);
                return;
            }

            var here = _map.LocalToTile(grid, grid.Comp, Transform(uid).Coordinates);
            var at = _map.LocalToTile(grid, grid.Comp, pulledXform.Coordinates);

            // vg13 checks the pull was in reach before the step; a tile away from the tile left means it was.
            var toLeft = left - at;
            if (Math.Abs(toLeft.X) > 1 || Math.Abs(toLeft.Y) > 1)
            {
                StopPull(pulled, pullable, uid);
                return;
            }

            // vg13 forceMove(assailant.loc) on every step, for a neck grab or tighter.
            if (_grab.GetState(uid, pulled) >= VgGrabState.Neck)
            {
                if (at != left && Blocker(pulled, grid, at, left, ignore: uid) != null)
                {
                    StopPull(pulled, pullable, uid);
                    return;
                }

                if (!_buckle.IsBuckled(pulled) && at != here)
                {
                    MoveTo(pulled, grid, here, glide);
                    PullAfter(pulled, grid, at, glide);
                }

                return;
            }

            var offset = at - here;
            if (Math.Abs(offset.X) <= 1 && Math.Abs(offset.Y) <= 1 && (offset.X == 0 || offset.Y == 0))
                return;

            if (toLeft != Vector2i.Zero)
                Step(pulled, new Vector2(toLeft.X, toLeft.Y).GetDir(), glide, fromPull: true);

            // It couldn't follow (a closed door, a window) and is out of reach now.
            if (!Adjacent(pulled, grid, here))
                StopPull(pulled, pullable, uid);
        }
        finally
        {
            _pullingActive.Remove(uid);
        }
    }

    /// <summary>
    ///     vg13 forceMove() onto another thing's tile (a neck grab hauling its victim in): no density checks, gliding
    ///     there if it's on the same grid. Server only.
    /// </summary>
    public void ForceMoveOnto(EntityUid uid, EntityUid onto)
    {
        if (!MovesHere(uid))
            return;

        var xform = Transform(uid);
        var ontoXform = Transform(onto);
        if (xform.GridUid is { } gridUid && xform.ParentUid == gridUid && ontoXform.ParentUid == gridUid &&
            TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var target = _map.LocalToTile(gridUid, grid, ontoXform.Coordinates);
            if (_map.LocalToTile(gridUid, grid, xform.Coordinates) != target)
                MoveTo(uid, (gridUid, grid), target, PushSwapGlide);
            return;
        }

        _transform.SetCoordinates(uid, xform, ontoXform.Coordinates);
    }

    /// <summary>
    ///     vg13 Move_Pulled(), from clicking a tile: what you pull steps one tile towards it, if it's next to you and
    ///     you're free to move. A dense thing won't be pulled onto your own tile.
    /// </summary>
    public bool MovePulled(EntityUid user, EntityCoordinates dest)
    {
        if (!Handles(user) || !CanMove(user) || Restrained(user) ||
            !TryComp<PullerComponent>(user, out var puller) || puller.Pulling is not { } pulled)
        {
            return false;
        }

        var userXform = Transform(user);
        var pulledXform = Transform(pulled);
        if (pulledXform.Anchored || userXform.GridUid is not { } gridUid || pulledXform.ParentUid != gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            return false;
        }

        var here = _map.LocalToTile(gridUid, grid, userXform.Coordinates);
        var at = _map.LocalToTile(gridUid, grid, pulledXform.Coordinates);
        var to = _map.LocalToTile(gridUid, grid, _transform.WithEntityId(dest, gridUid));
        var reach = at - here;
        if (Math.Abs(reach.X) > 1 || Math.Abs(reach.Y) > 1 || to == at)
            return false;

        if (to == here && TryComp<PhysicsComponent>(pulled, out var body) && body.Hard && body.CanCollide)
            return false;

        var dir = new Vector2(to.X - at.X, to.Y - at.Y).GetDir();
        var glide = Delay(user, false) ?? TickLag;
        return Step(pulled, dir, glide);
    }
}

/// <summary>
///     Raised on a door a mob's bump just opened (vg13 Bumped()), for doors that shut again after a bump.
/// </summary>
[ByRefEvent]
public readonly record struct VgDoorBumpOpenedEvent(EntityUid User);
