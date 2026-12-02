using System.Numerics;
using Content.Shared._VG.Movement;
using Content.Shared.Camera;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._VG.Movement;

/// <summary>
///     Draws BYOND glide: a thing that stepped onto a tile is already there, but its sprite slides over from where it was
///     across the step's glide time, and the local player's view slides with them. The slide is a sprite offset (added to
///     whatever offset other code gives the sprite) and an eye offset, and it also undoes the engine's own one-tick lerp
///     of the jump.
/// </summary>
public sealed partial class VgGlideSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedContentEyeSystem _eye = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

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
        // A slide of something this client doesn't predict: draw it from now, not from when the server started it.
        // The local player's own steps are predicted, and their states only catch up with what was drawn.
        if (ent.Comp.Start > ent.Comp.SeenStart && ent.Owner != _player.LocalEntity)
        {
            ent.Comp.Pending = true;
            ent.Comp.ReceivedTick = _timing.CurTick;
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
        var realNow = _timing.RealTime;
        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var local = _player.LocalEntity;
        var localGliding = false;

        var query = EntityQueryEnumerator<VgGlideComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var glide, out var sprite, out var xform))
        {
            // A new slide: one from a server state starts now, a predicted one when prediction said it did. A start
            // older than the newest drawn is a predicted step the server undid: draw that older slide instead.
            if (glide.Start != glide.SeenStart && (glide.Start > glide.SeenStart || uid == local))
            {
                glide.ClientStart = glide.Pending ? now : glide.Start;
                glide.ClientStartReal = realNow - (now - glide.ClientStart);
                glide.SeenStart = glide.Start;
            }
            glide.Pending = false;

            var delta = Vector2.Zero;
            if (glide.Duration > TimeSpan.Zero && realNow < glide.ClientStartReal + glide.Duration)
            {
                var offset = VgTileMovementSystem.GlideOffset(glide, glide.ClientStartReal, realNow);

                // The engine lerps the jump over a tick itself; draw from where it really is instead. For something
                // this client doesn't move, a lerp that began after its newest slide arrived is the next move, whose
                // slide is still on its way: keep drawing this slide from where the lerp started (or it would jump
                // to the new tile and back when that slide arrives).
                var real = xform.LocalPosition;
                if (xform.ActivelyLerping && xform.NextPosition is { } next)
                {
                    real = uid == local || IsRidden(uid, local) || glide.ReceivedTick >= xform.LastLerp
                        ? next
                        : xform.PrevPosition;
                }
                var local2 = real + offset - xform.LocalPosition;
                if (local2.LengthSquared() > 0.000001f)
                    delta = _transform.GetWorldRotation(xform.ParentUid).RotateVec(local2);
            }

            glide.WorldOffset = delta;
            ApplySprite(uid, glide, sprite, xform, delta, eyeRotation);

            if (uid == local)
            {
                glide.EyeOffset = delta;
                localGliding = delta != Vector2.Zero;
            }
        }

        // Riders (buckled, so parented to what they sit on) glide with their vehicle or chair.
        var riders = EntityQueryEnumerator<Content.Shared.Buckle.Components.BuckleComponent, VgGlideComponent, SpriteComponent, TransformComponent>();
        while (riders.MoveNext(out var rider, out var buckle, out var riderGlide, out var riderSprite, out var riderXform))
        {
            if (buckle.BuckledTo is not { } strap || riderXform.ParentUid != strap ||
                !TryComp<VgGlideComponent>(strap, out var strapGlide) || strapGlide.WorldOffset == Vector2.Zero)
            {
                continue;
            }

            riderGlide.WorldOffset = strapGlide.WorldOffset;
            ApplySprite(rider, riderGlide, riderSprite, riderXform, strapGlide.WorldOffset, eyeRotation);
            if (rider == local)
            {
                riderGlide.EyeOffset = strapGlide.WorldOffset;
                localGliding = true;
            }
        }

        // Once more after the slide ends, to settle the view back.
        if (local != null && (localGliding || _eyeGliding))
            if (TryComp<EyeComponent>(local.Value, out var eyeComp))
                _eye.UpdateEyeOffset((local.Value, eyeComp));
        _eyeGliding = localGliding;
    }

    private bool IsRidden(EntityUid uid, EntityUid? local)
    {
        return local != null && TryComp<Content.Shared.Buckle.Components.BuckleComponent>(local, out var buckle) && buckle.BuckledTo == uid;
    }

    /// <summary>
    ///     How far from its real position the thing is drawn this frame, in world coordinates: add it to the world
    ///     position of anything drawn over a sprite so it follows the glide.
    /// </summary>
    public Vector2 DrawOffset(EntityUid uid)
    {
        return TryComp<VgGlideComponent>(uid, out var glide) ? glide.WorldOffset : Vector2.Zero;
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
