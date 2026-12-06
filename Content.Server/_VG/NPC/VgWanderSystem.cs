using Content.Shared._VG.Movement;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.NPC;

/// <summary>vg13 simple_animal Life() wandering (simple_animal.dm, monkey life.dm).</summary>
public sealed class VgWanderSystem : EntitySystem
{
    /// <summary>vg13's mob Life() rate.</summary>
    public static readonly TimeSpan Turn = TimeSpan.FromSeconds(2);

    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private VgTileMovementSystem _tileMovement = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWanderComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgWanderComponent> ent, ref MapInitEvent args)
    {
        // Spread the mobs over the tick so a room of chickens doesn't step in unison.
        ent.Comp.NextTurn = _timing.CurTime + Turn * _random.NextDouble();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgWanderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var wander, out var xform))
        {
            if (now < wander.NextTurn)
                continue;
            wander.NextTurn += Turn;
            if (wander.NextTurn < now)
                wander.NextTurn = now + Turn;

            if (!CanWander(uid, wander, xform))
                continue;

            wander.TurnsSinceMove++;
            if (wander.TurnsSinceMove < wander.TurnsPerMove)
                continue;
            wander.TurnsSinceMove = 0;

            if (wander.Chance < 1f && !_random.Prob(wander.Chance))
                continue;

            _tileMovement.Step(uid, _random.Pick(Cardinals), wander.Glide);
        }
    }

    /// <summary>
    ///     vg13: no client, not anchored, on a turf (not in a closet), able to move, not pulled.
    /// </summary>
    public bool CanWander(EntityUid uid, VgWanderComponent wander, TransformComponent xform)
    {
        if (HasComp<ActorComponent>(uid) || xform.Anchored || xform.GridUid == null)
            return false;
        if (_containers.IsEntityInContainer(uid))
            return false;
        if (!_mobState.IsAlive(uid) || !_blocker.CanMove(uid))
            return false;
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            return false;
        return !(wander.StopWhenPulled && _pulling.IsPulled(uid));
    }
}
