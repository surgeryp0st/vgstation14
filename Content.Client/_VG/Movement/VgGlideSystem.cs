using System.Numerics;
using Content.Shared._VG.Movement;
using Content.Shared.Camera;
using Content.Shared.Movement.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._VG.Movement;

/// <summary>
///     Draws BYOND glide. The server moves a thing a whole tile and starts its slide (<see cref="VgGlideComponent"/>);
///     this draws it where the slide says, and nowhere else, for everything (the local player too: nothing spatial is
///     predicted). The slide is a sprite offset from wherever the engine has the transform this frame, so the engine's
///     own interpolation (which starts towards the next server state a tick before that state, and the slide with it,
///     arrives) never shows. The local player's view moves with their slide.
/// </summary>
/// <remarks>
///     Slides are timed on one steady mapping from server time to the client's real clock, so the slides of a walk
///     join up exactly, whenever each state happens to arrive (within a frame or two). BYOND does the same: the client sees "moved from A to B,
///     glide this fast" and animates it, all on one timeline.
/// </remarks>
public sealed partial class VgGlideSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgStepPredictionSystem _prediction = default!;

    /// <summary>
    ///     How far the server-to-real clock offset eases back earlier with each sample, when states arrive sooner than
    ///     it allows for.
    /// </summary>
    private static readonly TimeSpan ClockEase = TimeSpan.FromMilliseconds(0.5);

    /// <summary>
    ///     A sample this far off is a jump (a pause, a reconnect, a lag spike): start over from it.
    /// </summary>
    private static readonly TimeSpan ClockResync = TimeSpan.FromSeconds(0.25);

    private TimeSpan? _serverToReal;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(TransformSystem));
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        UpdatesAfter.Add(typeof(EyeSystem));

        SubscribeLocalEvent<VgGlideComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    private void OnHandleState(Entity<VgGlideComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        var glide = ent.Comp;
        if (glide.MappedStart == glide.Start)
            return;

        // A new slide arrived now: how far behind real time its start is. The offset follows the latest arrival
        // (easing back slowly), so a slide never starts before the state that carries it is here, and the slides of
        // a walk, all on the same offset, join up exactly: a late state delays the walk a little instead of making
        // it jump ahead.
        var sample = _timing.RealTime - glide.Start;
        if (_serverToReal is not { } offset || (sample - offset).Duration() > ClockResync)
            _serverToReal = sample;
        else
            _serverToReal = sample > offset ? sample : offset - ClockEase;

        MapStart(glide);
    }

    /// <summary>
    ///     Puts a new slide on the client's real clock.
    /// </summary>
    private void MapStart(VgGlideComponent glide)
    {
        if (glide.MappedStart == glide.Start || _serverToReal is not { } offset)
            return;

        // Remember the slide being replaced (as it was mapped), to finish it if this one is early.
        glide.PrevTo = glide.SlideTo;
        glide.PrevOffset = glide.SlideOffset;
        glide.PrevStartReal = glide.ClientStartReal;
        glide.PrevDuration = glide.SlideDuration;

        glide.MappedStart = glide.Start;
        glide.ClientStartReal = glide.Start + offset;
        glide.SlideTo = glide.To;
        glide.SlideOffset = glide.Offset;
        glide.SlideDuration = glide.Duration;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var realNow = _timing.RealTime;
        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var local = _player.LocalEntity;
        var localGliding = false;

        var query = EntityQueryEnumerator<VgGlideComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var glide, out var sprite, out var xform))
        {
            MapStart(glide);

            var delta = Vector2.Zero;
            var serverDrawn = Drawn(uid == local, glide, xform, realNow);
            if (uid == local && _prediction.TryGetDrawn(uid, xform, serverDrawn, realNow, out var predicted))
                serverDrawn = predicted;
            if (serverDrawn is { } drawn)
            {
                var local2 = drawn - xform.LocalPosition;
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

        // The eye itself glides (after the engine put it on the mob's tile this frame), not just its offset: the
        // field of view is cast from the eye's position, so it slides with the mob instead of stepping a tile.
        // A driver's eye follows the vehicle (SS14's VehicleSystem targets it), so it glides with the vehicle.
        if (TryComp<EyeComponent>(local, out var eyeComp) && eyeComp.Eye is { } eye)
        {
            var offset = Vector2.Zero;
            if (eyeComp.Target == null || eyeComp.Target == local)
            {
                if (localGliding && TryComp<VgGlideComponent>(local, out var localGlide))
                    offset = localGlide.EyeOffset;
            }
            else if (TryComp<VgGlideComponent>(eyeComp.Target, out var targetGlide))
            {
                offset = targetGlide.WorldOffset;
            }

            if (offset != Vector2.Zero)
                eye.Position = new MapCoordinates(eye.Position.Position + offset, eye.Position.MapId);
        }
    }

    /// <summary>
    ///     Where the slide has the thing this frame, in its parent's coordinates; null if the thing isn't on its slide
    ///     (it was moved some other way since: teleported, thrown, picked up), and is drawn where it is.
    /// </summary>
    private Vector2? Drawn(bool local, VgGlideComponent glide, TransformComponent xform, TimeSpan realNow)
    {
        if (glide.Duration <= TimeSpan.Zero || glide.Parent != xform.ParentUid)
            return null;

        // The local player's own steps, drawn already when they were predicted (VgStepPredictionSystem).
        if (local && _prediction.DrawnAlready(glide))
            return null;

        // On the slide's end tile, or the engine already easing it off towards a move whose slide hasn't arrived yet.
        if (!Close(xform.LocalPosition, glide.To) && !(xform.ActivelyLerping && Close(xform.PrevPosition, glide.To)))
            return null;

        // Not due yet: the slide before it is still finishing (it ends where this one starts).
        if (realNow < glide.ClientStartReal && glide.PrevDuration > TimeSpan.Zero)
        {
            var before = (float) Math.Clamp((realNow - glide.PrevStartReal) / glide.PrevDuration, 0, 1);
            return glide.PrevTo + glide.PrevOffset * (1 - before);
        }

        var progress = (float) Math.Clamp((realNow - glide.ClientStartReal) / glide.Duration, 0, 1);
        return glide.To + glide.Offset * (1 - progress);
    }

    private static bool Close(Vector2 a, Vector2 b)
    {
        return (a - b).LengthSquared() < 0.0001f;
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
    ///     The sprite's offset as other code set it, without the slide (which is drawn as part of it). Overlays drawn
    ///     over a sprite use this and add <see cref="DrawOffset"/>, or they'd get the slide twice.
    /// </summary>
    public Vector2 BaseSpriteOffset(EntityUid uid, SpriteComponent sprite)
    {
        return TryComp<VgGlideComponent>(uid, out var glide) && glide.Drawn && sprite.Offset == glide.SpriteWritten
            ? glide.SpriteBase
            : sprite.Offset;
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
