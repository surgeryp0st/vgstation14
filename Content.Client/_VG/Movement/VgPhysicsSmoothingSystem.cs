using System.Numerics;
using Content.Shared._VG.Movement;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Client._VG.Movement;

/// <summary>
///     Draws things SS14 physics still moves (bullets, items in airflow or on SS14 conveyors, anything shoved by
///     physics) smoothly between server states. With BYOND's network timing (<see cref="VgNetTimingSystem"/>) states
///     aren't eased into, so these jumped 30 times a second. Between states the sprite carries on along the thing's
///     velocity (for at most a tick and a half), and when a state lands somewhere else than drawn, the difference
///     fades out over a tick instead of snapping. Only the sprite moves: the entity stays where the server put it.
///     vg13 tile movers glide instead (<see cref="VgGlideSystem"/>).
/// </summary>
public sealed class VgPhysicsSmoothingSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    ///     A state further off than this from where the thing was drawn is a teleport: no fading.
    /// </summary>
    private const float MaxCorrection = 2f;

    /// <summary>
    ///     How far ahead of the last state the sprite may run, in ticks.
    /// </summary>
    private const float MaxExtrapolationTicks = 1.5f;

    public override void Initialize()
    {
        base.Initialize();
        _transform.OnGlobalMoveEvent += OnMove;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _transform.OnGlobalMoveEvent -= OnMove;
    }

    private void OnMove(ref MoveEvent ev)
    {
        if (!_timing.ApplyingState || ev.OnlyRotation)
            return;

        var uid = ev.Sender;
        if (HasComp<VgGlideComponent>(uid) || HasComp<VgTileMoverComponent>(uid) || uid == _player.LocalEntity ||
            !HasComp<SpriteComponent>(uid) || !HasComp<PhysicsComponent>(uid))
        {
            return;
        }

        // Into or out of a container, or across grids: nothing to carry on from.
        var xform = ev.Component;
        if (ev.ParentChanged || xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid)
        {
            if (TryComp<VgSmoothComponent>(uid, out var stale))
                Clear(uid, stale);
            return;
        }

        var smooth = EnsureComp<VgSmoothComponent>(uid);
        var oldWorld = _transform.ToMapCoordinates(ev.OldPosition).Position;
        var newWorld = _transform.ToMapCoordinates(ev.NewPosition).Position;
        var correction = oldWorld + smooth.Delta - newWorld;
        smooth.Correction = correction.Length() > MaxCorrection ? Vector2.Zero : correction;
        smooth.StateTime = _timing.RealTime;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        var tick = (float) _timing.TickPeriod.TotalSeconds;
        var eyeRotation = _eyeManager.CurrentEye.Rotation;

        var query = EntityQueryEnumerator<VgSmoothComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var smooth, out var sprite, out var xform))
        {
            var elapsed = (float) (now - smooth.StateTime).TotalSeconds;
            var velocity = _physics.GetMapLinearVelocity(uid, xform: xform);
            var fade = MathF.Max(0, 1 - elapsed / tick);

            if (velocity.LengthSquared() < 0.0001f && fade <= 0)
            {
                Clear(uid, smooth, sprite);
                continue;
            }

            var delta = velocity * MathF.Min(elapsed, tick * MaxExtrapolationTicks) + smooth.Correction * fade;
            Apply(smooth, sprite, xform, delta, eyeRotation);
        }
    }

    private void Clear(EntityUid uid, VgSmoothComponent smooth, SpriteComponent? sprite = null)
    {
        if (Resolve(uid, ref sprite, false) && smooth.Drawn && sprite.Offset == smooth.SpriteWritten)
            sprite.Offset = smooth.SpriteBase;
        RemComp<VgSmoothComponent>(uid);
    }

    /// <summary>
    ///     Shifts the sprite by a world-space delta on top of the offset other code gave it, as
    ///     <see cref="VgGlideSystem"/> does.
    /// </summary>
    private void Apply(VgSmoothComponent smooth, SpriteComponent sprite, TransformComponent xform, Vector2 worldDelta, Angle eyeRotation)
    {
        var baseOffset = smooth.Drawn && sprite.Offset == smooth.SpriteWritten ? smooth.SpriteBase : sprite.Offset;

        Angle frame;
        if (sprite.NoRotation)
        {
            frame = -eyeRotation;
        }
        else
        {
            var worldRotation = _transform.GetWorldRotation(xform);
            frame = worldRotation;
            if (sprite.SnapCardinals)
                frame -= (worldRotation + eyeRotation).Reduced().FlipPositive().GetCardinalDir().ToAngle();
        }

        var offset = baseOffset + (-frame).RotateVec(worldDelta);
        sprite.Offset = offset;
        smooth.SpriteBase = baseOffset;
        smooth.SpriteWritten = offset;
        smooth.Drawn = true;
        smooth.Delta = worldDelta;
    }
}

/// <summary>
///     Client-only: where <see cref="VgPhysicsSmoothingSystem"/> is drawing a physics-moved thing.
/// </summary>
[RegisterComponent]
public sealed partial class VgSmoothComponent : Component
{
    /// <summary>
    ///     When the last server state moved it (real time).
    /// </summary>
    [ViewVariables]
    public TimeSpan StateTime;

    /// <summary>
    ///     How far from the new state it was drawn when that state came in (world space); fades out over a tick.
    /// </summary>
    [ViewVariables]
    public Vector2 Correction;

    /// <summary>
    ///     The world-space shift drawn last frame.
    /// </summary>
    [ViewVariables]
    public Vector2 Delta;

    [ViewVariables]
    public Vector2 SpriteBase;

    [ViewVariables]
    public Vector2 SpriteWritten;

    [ViewVariables]
    public bool Drawn;
}
