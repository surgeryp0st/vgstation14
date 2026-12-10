using Content.Shared.Doors.Components;
using System.Linq;
using System.Numerics;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Movement;
using Content.Shared.Movement.Pulling.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.Timing;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._VG.Movement;

/// <summary>
///     Own-step prediction (<c>vg.step_prediction</c>): the local player's mob is drawn stepping the tick its key is
///     pressed, instead of a round trip later. Draw-only: the server still makes every step, and the transform stays the
///     server's. The shared step checks tell this system, on the tick the server will step, that a step will be tried
///     (<see cref="VgStepPredictedEvent"/>); this guesses whether it's clear with the same <c>Blocker</c> the server uses,
///     and the mob is drawn along the guessed steps. Each server state is checked against the guess for its tick; if the
///     server did something else (someone stepped in the way, a push, a door), the mob glides back to where the server
///     has it, and prediction waits for the server to catch up before guessing again.
/// </summary>
public sealed partial class VgStepPredictionSystem : EntitySystem
{
    [Dependency] private IClientGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;

    /// <summary>
    ///     How long a correction back to the server's position takes.
    /// </summary>
    private static readonly TimeSpan CorrectionTime = TimeSpan.FromSeconds(0.1);

    /// <summary>
    ///     How late the server may make a guessed step (its input arriving a little late) before the guess counts as
    ///     wrong.
    /// </summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(0.1);

    private readonly List<PredictedStep> _steps = new();

    /// <summary>
    ///     Guessed steps that moved the mob, kept a moment after they're drawn: the server's slide for each of them is
    ///     the same step, already drawn, and isn't replayed (<see cref="DrawnAlready"/>).
    /// </summary>
    private readonly List<(TimeSpan Time, Vector2 To)> _drawn = new();
    private EntityUid? _owner;
    private EntityUid? _grid;

    /// <summary>
    ///     The last tick a step was tried that isn't in <see cref="_steps"/>: until the server's state has passed it,
    ///     where the server has the mob says nothing about where it's going, so nothing is guessed.
    /// </summary>
    private GameTick _unpredicted;

    /// <summary>
    ///     The tick of a step left to the server (a bump) while guessed steps were still out: from the server's state
    ///     for it on, the server has the mob, and the guesses only finish being drawn.
    /// </summary>
    private GameTick? _handoff;



    /// <summary>
    ///     Server slides that started before this (server time) were drawn already by prediction, and aren't replayed.
    /// </summary>
    public TimeSpan PredictedUntil { get; private set; } = TimeSpan.MinValue;

    /// <summary>
    ///     How many times the guess was wrong and the mob glided back (for tests and debugging).
    /// </summary>
    [ViewVariables]
    public int Corrections { get; private set; }

    /// <summary>
    ///     Whether guessed steps are being drawn.
    /// </summary>
    public bool Predicting => _steps.Count > 0;

    /// <summary>
    ///     Where the last guessed step ends, in the grid's coordinates.
    /// </summary>
    public Vector2? PredictedTo => _steps.Count > 0 ? _steps[^1].To : null;

    private Vector2 _correctionFrom;
    private TimeSpan _correctionStart;
    private bool _correcting;

    private Direction? _facing;
    private bool _overriding;

    /// <param name="DrawFrom">Where the step is drawn from, if not <paramref name="From"/>: the first guess after the
    ///     server had the mob starts where it was drawn, partway through a server slide (a push, a swap), so it carries on
    ///     from there instead of jumping to the tile.</param>
    private record struct PredictedStep(GameTick Tick, TimeSpan Time, Vector2 From, Vector2 To, Direction Dir, TimeSpan StartReal,
        TimeSpan Duration, Vector2? DrawFrom = null);

    /// <summary>
    ///     Where the local mob was drawn last frame, in its grid's coordinates.
    /// </summary>
    private (EntityUid Grid, Vector2 Pos)? _lastDrawn;

    /// <summary>
    ///     Steps made while waiting for the server to catch up, guessed once it has.
    /// </summary>
    private readonly List<PendingStep> _pending = new();

    private record struct PendingStep(GameTick Tick, TimeSpan Time, Direction Dir, TimeSpan Glide);

    /// <summary>
    ///     How long a guess that doesn't move takes to settle from where the mob was drawn onto its tile.
    /// </summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(0.1);

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, VgCCVars.StepPrediction, value =>
        {
            _tile.PredictLocalSteps = value;
            if (!value)
                Reset();
        }, true);
        SubscribeLocalEvent<VgTileMoverComponent, VgStepPredictedEvent>(OnStepPredicted);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Reset());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _tile.PredictLocalSteps = false;
    }

    private void OnStepPredicted(Entity<VgTileMoverComponent> ent, ref VgStepPredictedEvent args)
    {
        var tick = _timing.CurTick;
        var xform = Transform(ent);
        if (_owner != ent.Owner)
        {
            Reset();
            _owner = ent.Owner;
        }

        // Things the server moves along with the step (what you pull), diagonal steps (ghosts) and steps between
        // grids aren't guessed.
        if (!Guessable(ent, xform, args.Dir, out var grid) || _steps.Count > 0 && _grid != grid.Owner)
        {
            Unpredicted(tick);
            _pending.Clear();
            return;
        }

        // Waiting for the server to catch up (after a step it settled, or a wrong guess): the step is kept, to be
        // guessed once the server's state has caught up, instead of pushing the wait further out (a walk faster than
        // the round trip would never catch up).
        if (_correcting || _handoff != null || _unpredicted > _timing.LastRealTick)
        {
            _pending.Add(new PendingStep(tick, _timing.CurTime, args.Dir, args.Glide));
            return;
        }

        // Steps made while waiting that the server's state doesn't have yet: guessed now, from where it has the mob.
        _grid = grid.Owner;
        foreach (var pending in _pending)
        {
            if (pending.Tick <= _timing.LastRealTick)
                continue;

            if (!Guess(ent, grid, xform, pending.Tick, pending.Time, pending.Dir, pending.Glide))
            {
                _pending.Clear();
                Unpredicted(tick);
                return;
            }
        }

        _pending.Clear();
        if (!Guess(ent, grid, xform, tick, _timing.CurTime, args.Dir, args.Glide))
            Unpredicted(tick);
    }

    /// <summary>
    ///     Guesses a step the server makes on <paramref name="tick"/>. False if it's the server's to settle.
    /// </summary>
    private bool Guess(EntityUid ent, Entity<MapGridComponent> grid, TransformComponent xform, GameTick tick, TimeSpan time,
        Direction dir, TimeSpan glide)
    {
        var from = _steps.Count > 0 ? _steps[^1].To : _map.TileCenterToVector(grid, _map.LocalToTile(grid, grid.Comp, xform.Coordinates));
        var fromTile = _map.LocalToTile(grid, grid.Comp, new EntityCoordinates(grid, from));
        var toTile = fromTile + dir.ToIntVec();
        // Off the grid's edge the server takes the mob off the grid onto the map, which the guess (in the grid's
        // coordinates) can't follow: the step is the server's to draw, or its slide would replay behind the guess.
        if (!_map.TryGetTileRef(grid, grid.Comp, toTile, out var toRef) || toRef.Tile.IsEmpty)
        {
            if (_steps.Count > 0)
                _handoff = tick;
            return false;
        }

        var blocker = _tile.Blocker(ent, grid, fromTile, toTile);

        // Bumping what can move (a mob, a crate) or a door is the server's to settle: a push, a swap or a door that
        // opens. Guessing "blocked" there makes the mob stop and then lurch after the server's step, so it isn't
        // guessed, and the step is drawn when the server makes it.
        if (blocker is { } obstacle && (!Transform(obstacle).Anchored || HasComp<VgTileMoverComponent>(obstacle) || HasComp<DoorComponent>(obstacle)))
        {
            if (_steps.Count > 0)
                _handoff = tick;
            return false;
        }

        var to = blocker == null ? _map.TileCenterToVector(grid, toTile) : from;

        // Back to back with the step before, so a walk is one slide; otherwise from now.
        var realNow = _timing.RealTime;
        var startReal = realNow;
        if (_steps.Count > 0)
        {
            var end = _steps[^1].StartReal + _steps[^1].Duration;
            if (end > realNow - _timing.TickPeriod)
                startReal = end;
        }

        var duration = to == from ? TimeSpan.Zero : glide;
        Vector2? drawFrom = null;
        if (_steps.Count == 0 && _lastDrawn is { } last && last.Grid == grid.Owner && !Close(last.Pos, from) &&
            (last.Pos - from).LengthSquared() < 2)
        {
            drawFrom = last.Pos;
            if (duration == TimeSpan.Zero)
                duration = SettleTime;
        }

        _steps.Add(new PredictedStep(tick, time, from, to, dir, startReal, duration, drawFrom));
        if (to != from)
        {
            _drawn.RemoveAll(x => _timing.CurTime - x.Time > TimeSpan.FromSeconds(1));
            _drawn.Add((time, to));
        }
        _facing = dir;
        return true;
    }

    private bool Guessable(EntityUid uid, TransformComponent xform, Direction dir, out Entity<MapGridComponent> grid)
    {
        grid = default;
        if (dir is not (Direction.North or Direction.South or Direction.East or Direction.West))
            return false;

        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling != null)
            return false;

        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        return true;
    }

    private void Unpredicted(GameTick tick)
    {
        if (tick > _unpredicted)
            _unpredicted = tick;
    }

    /// <summary>
    ///     Whether a server slide of the local player's mob is one of the guessed steps, drawn already: one that ends
    ///     where a guessed step ended and started within <see cref="Grace"/> of it (the server makes a step a tick or
    ///     two later than guessed when the key press reaches it late).
    /// </summary>
    public bool DrawnAlready(VgGlideComponent glide)
    {
        if (glide.Start <= PredictedUntil)
            return true;

        foreach (var (time, to) in _drawn)
        {
            if (Close(glide.To, to) && (glide.Start - time).Duration() <= Grace)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Where the local player's mob is drawn this frame, in its parent's coordinates, while prediction (or a
    ///     correction) has it; otherwise false, and its slides are drawn as anyone's.
    /// </summary>
    public bool TryGetDrawn(EntityUid uid, TransformComponent xform, Vector2? serverDrawn, TimeSpan realNow, out Vector2 drawn)
    {
        drawn = default;
        if (uid != _owner || uid != _player.LocalEntity)
            return false;

        Reconcile(uid, xform, realNow);

        if (_correcting)
        {
            var target = serverDrawn ?? xform.LocalPosition;
            var progress = (float) Math.Clamp((realNow - _correctionStart) / CorrectionTime, 0, 1);
            if (progress >= 1)
            {
                _correcting = false;
                _lastDrawn = (xform.ParentUid, target);
                return false;
            }

            drawn = Vector2.Lerp(_correctionFrom, target, progress);
            _lastDrawn = (xform.ParentUid, drawn);
            return true;
        }

        if (_steps.Count == 0)
        {
            _lastDrawn = (xform.ParentUid, serverDrawn ?? xform.LocalPosition);
            return false;
        }

        drawn = PathAt(realNow);
        _lastDrawn = (xform.ParentUid, drawn);
        return true;
    }

    private Vector2 PathAt(TimeSpan realNow)
    {
        foreach (var step in _steps)
        {
            var from = step.DrawFrom ?? step.From;
            if (realNow < step.StartReal)
                return from;

            if (realNow < step.StartReal + step.Duration)
                return Vector2.Lerp(from, step.To, (float) ((realNow - step.StartReal) / step.Duration));
        }

        return _steps[^1].To;
    }

    /// <summary>
    ///     Checks the guess against the latest server state, and lets go of steps the server has made and that have
    ///     been drawn.
    /// </summary>
    private void Reconcile(EntityUid uid, TransformComponent xform, TimeSpan realNow)
    {
        if (_steps.Count == 0)
        {
            _handoff = null;
            return;
        }

        if (xform.ParentUid != _grid || !TryComp<MapGridComponent>(_grid, out var gridComp))
        {
            // Moved off the grid some other way: just show where it is.
            _steps.Clear();
            _handoff = null;
            ReleaseFacing();
            return;
        }

        var grid = new Entity<MapGridComponent>(_grid.Value, gridComp);
        var server = _map.TileCenterToVector(grid, _map.LocalToTile(grid, grid.Comp, xform.Coordinates));
        var lastServer = _timing.LastRealTick;

        // Handed off to the server: once it has the step, let the guesses finish drawing, then draw the server's.
        if (_handoff is { } handoff && lastServer >= handoff)
        {
            var last = _steps[^1];
            if (realNow >= last.StartReal + last.Duration)
            {
                PredictedUntil = last.Time + _timing.TickPeriod / 2;
                _steps.Clear();
                _handoff = null;
                ReleaseFacing();
            }

            return;
        }

        if (Close(server, Expected(lastServer)))
        {
            // Confirmed so far: drop the steps the server has made and that are drawn.
            while (_steps.Count > 0 && _steps[0].Tick <= lastServer && realNow >= _steps[0].StartReal + _steps[0].Duration)
            {
                var done = _steps[0];
                _steps.RemoveAt(0);
                if (_steps.Count == 0)
                {
                    // Its slides on the server were drawn already.
                    PredictedUntil = done.Time + _timing.TickPeriod / 2;
                    ReleaseFacing();
                }
            }

            return;
        }

        // A step can reach the server a little late; wait a moment before calling it wrong. It can be made a little
        // early too: the server steps on its own move delay while the key is held, so after a hitch on the client (or
        // in the integration tests' lockstep) its steps come a few ticks before the guessed ones.
        var graceTicks = (uint) Math.Ceiling(Grace / _timing.TickPeriod);
        for (uint i = 1; i <= graceTicks; i++)
        {
            if (i < lastServer.Value && Close(server, Expected(new GameTick(lastServer.Value - i))) ||
                Close(server, Expected(new GameTick(lastServer.Value + i))))
            {
                return;
            }
        }

        // Wrong: glide back to the server's position, and wait for the server before guessing again.
        Log.Debug($"Step guess wrong at server tick {lastServer} (client {_timing.CurTick}): server {server}, guessed " +
                  string.Join(", ", _steps.Select(x => $"{x.Tick}:{x.From}->{x.To}")));
        _correctionFrom = PathAt(realNow);
        _correctionStart = realNow;
        _correcting = true;
        Corrections++;
        // The server's slides up to its latest state are where it has the mob now; later ones are drawn as they come.
        PredictedUntil = _timing.CurTime - _timing.TickPeriod * (_timing.CurTick.Value - lastServer.Value) + _timing.TickPeriod / 2;
        Unpredicted(_timing.CurTick);
        _steps.Clear();
        _handoff = null;
        ReleaseFacing();
    }

    /// <summary>
    ///     Where the guess has the mob after the server's tick <paramref name="tick"/>.
    /// </summary>
    private Vector2 Expected(GameTick tick)
    {
        var expected = _steps[0].From;
        foreach (var step in _steps)
        {
            if (step.Tick > tick)
                break;
            expected = step.To;
        }

        return expected;
    }

    private static bool Close(Vector2 a, Vector2 b)
    {
        return (a - b).LengthSquared() < 0.0001f;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // Face the way of the last guessed step: the server turns the mob when it steps (or bumps), a round trip later.
        if (_facing is not { } facing || _owner is not { } owner || _grid is not { } grid || !TryComp<SpriteComponent>(owner, out var sprite))
            return;

        if (!_overriding && sprite.EnableDirectionOverride)
            return;

        var world = _transform.GetWorldRotation(grid) + facing.ToAngle();
        sprite.DirectionOverride = (world + _eye.CurrentEye.Rotation).GetCardinalDir();
        sprite.EnableDirectionOverride = true;
        _overriding = true;
    }

    private void ReleaseFacing()
    {
        _facing = null;
        if (!_overriding)
            return;

        _overriding = false;
        if (_owner is { } owner && TryComp<SpriteComponent>(owner, out var sprite))
            sprite.EnableDirectionOverride = false;
    }

    private void Reset()
    {
        _steps.Clear();
        _drawn.Clear();
        _correcting = false;
        _handoff = null;
        _lastDrawn = null;
        _pending.Clear();
        ReleaseFacing();
        _owner = null;
        _grid = null;
    }
}
