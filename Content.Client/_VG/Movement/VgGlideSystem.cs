using System.Numerics;
using Content.Shared._VG.Movement;
using Content.Shared.Camera;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Client._VG.Movement;

/// <summary>
///     Draws BYOND glide: a thing that stepped onto a tile is already there, but its sprite slides over from where it was
///     across the step's glide time, and the local player's view slides with them. The slide is a sprite offset (added to
///     whatever offset other code gives the sprite) and an eye offset, and it also undoes the engine's own one-tick lerp
///     of the jump.
/// </summary>
public sealed class VgGlideSystem : EntitySystem
{
    [Dependency] private readonly IEyeManager _eyeManager = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedContentEyeSystem _eye = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private bool _eyeGliding;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(TransformSystem));
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));

        SubscribeLocalEvent<VgGlideComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeLocalEvent<VgGlideComponent, GetEyeOffsetEvent>(OnGetEyeOffset);
    }

    private void OnHandleState(Entity<VgGlideComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        // Things this client predicts (the player, what they pull) are reset to the last server state every tick and
        // predicted forward again; that older state is no new slide. Their slides start when prediction says.
        if (TryComp<PhysicsComponent>(ent, out var physics) && physics.Predict)
            return;

        // A slide the client didn't predict: draw it from now, not from when the server started it.
        if (ent.Comp.Start != ent.Comp.SeenStart)
        {
            ent.Comp.SeenStart = ent.Comp.Start;
            ent.Comp.Pending = true;
        }
    }

    private void OnGetEyeOffset(Entity<VgGlideComponent> ent, ref GetEyeOffsetEvent args)
    {
        if (ent.Owner == _player.LocalEntity)
            args.Offset += ent.Comp.EyeOffset;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // What's drawn lags a tick behind: the engine draws between the last two ticks.
        var now = _timing.CurTime - _timing.TickPeriod + _timing.TickRemainder;
        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var local = _player.LocalEntity;
        var localGliding = false;

        var query = EntityQueryEnumerator<VgGlideComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var glide, out var sprite, out var xform))
        {
            // A slide this client predicted starts when prediction said it did.
            if (glide.Start != glide.SeenStart)
            {
                glide.SeenStart = glide.Start;
                glide.ClientStart = glide.Start;
                glide.Pending = false;
            }
            else if (glide.Pending)
            {
                glide.ClientStart = now;
                glide.Pending = false;
            }

            var delta = Vector2.Zero;
            if (glide.Duration > TimeSpan.Zero && now < glide.ClientStart + glide.Duration)
            {
                var offset = VgTileMovementSystem.GlideOffset(glide, glide.ClientStart, now);

                // The engine lerps positions over a tick itself; draw from where the thing really is instead. For what
                // this client predicts that's the lerp's end (the step just predicted); for the rest the engine lerps
                // from the current server state towards the next one it already has, so it's the lerp's start, or the
                // next step would show a tick early, a tile ahead.
                var real = xform.LocalPosition;
                if (xform.ActivelyLerping && xform.NextPosition is { } next)
                    real = xform.PredictedLerp ? next : xform.PrevPosition;
                var local2 = real + offset - xform.LocalPosition;
                if (local2.LengthSquared() > 0.000001f)
                    delta = _transform.GetWorldRotation(xform.ParentUid).RotateVec(local2);
            }

            ApplySprite(uid, glide, sprite, xform, delta, eyeRotation);

            if (uid == local)
            {
                glide.EyeOffset = delta;
                localGliding = delta != Vector2.Zero;
            }
        }

        // Once more after the slide ends, to settle the view back.
        if (local != null && (localGliding || _eyeGliding))
            if (TryComp<EyeComponent>(local.Value, out var eyeComp))
                _eye.UpdateEyeOffset((local.Value, eyeComp));
        _eyeGliding = localGliding;
    }

    /// <summary>
    ///     Shifts the sprite by <paramref name="worldDelta"/>, on top of the offset other code gave it. The sprite offset
    ///     is turned with the view for sprites that don't rotate, and with the entity for those that do.
    /// </summary>
    private void ApplySprite(EntityUid uid, VgGlideComponent glide, SpriteComponent sprite, TransformComponent xform, Vector2 worldDelta, Angle eyeRotation)
    {
        if (worldDelta == Vector2.Zero && !glide.Drawn)
            return;

        // Someone else set the offset since we last did: that's the new base.
        var baseOffset = glide.Drawn && sprite.Offset == glide.SpriteWritten ? glide.SpriteBase : sprite.Offset;

        if (worldDelta == Vector2.Zero)
        {
            sprite.Offset = baseOffset;
            glide.Drawn = false;
            return;
        }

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
        glide.SpriteBase = baseOffset;
        glide.SpriteWritten = offset;
        glide.Drawn = true;
    }
}
