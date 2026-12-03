using System.Numerics;
using Content.Shared._VG.WallMount;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._VG.WallMount;

/// <summary>
///     Draws vg13 pixel-offset objects shifted by their pixel_x/pixel_y. An object drawn onto a wall is hidden from the
///     far side of that wall, since in vg13 you only see it when you can see the turf it stands on.
/// </summary>
public sealed class VgPixelOffsetSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private IEyeManager _eye = default!;

    /// <summary>
    ///     An offset of at least this many pixels along an axis puts the object on the wall that way.
    /// </summary>
    private const float WallPixels = 16;

    private readonly HashSet<EntityUid> _hidden = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgPixelOffsetComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VgPixelOffsetComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeLocalEvent<VgPixelOffsetComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<VgPixelOffsetComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<VgPixelOffsetComponent> ent, ref ComponentStartup args)
    {
        Apply(ent);
    }

    private void OnHandleState(Entity<VgPixelOffsetComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Apply(ent);
    }

    private void OnMove(Entity<VgPixelOffsetComponent> ent, ref MoveEvent args)
    {
        if (args.OldRotation != args.NewRotation)
            Apply(ent);
    }

    private void OnShutdown(Entity<VgPixelOffsetComponent> ent, ref ComponentShutdown args)
    {
        _hidden.Remove(ent);
    }

    private void Apply(Entity<VgPixelOffsetComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var offset = ent.Comp.Pixels / EyeManager.PixelsPerMeter;
        // A rotating sprite turns its offset with the entity; undo that so the shift stays in map terms, as in BYOND.
        if (!sprite.NoRotation)
            offset = (-Transform(ent).LocalRotation).RotateVec(offset);

        _sprite.SetOffset((ent, sprite), offset);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var eye = _eye.CurrentEye.Position;
        var query = EntityQueryEnumerator<VgPixelOffsetComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var sprite, out var xform))
        {
            var wall = WallDirection(comp.Pixels);
            if (wall == Vector2.Zero)
                continue;

            var hide = false;
            if (xform.MapID == eye.MapId && eye.MapId != MapId.Nullspace && xform.ParentUid.IsValid())
            {
                // In the parent's (grid's) frame: is the eye past the wall the object is drawn on?
                var eyeLocal = Vector2.Transform(eye.Position, _xform.GetInvWorldMatrix(xform.ParentUid));
                hide = Vector2.Dot(eyeLocal - xform.LocalPosition, wall) > 1f;
            }

            if (hide == _hidden.Contains(uid))
                continue;

            if (hide)
                _hidden.Add(uid);
            else
                _hidden.Remove(uid);

            _sprite.SetVisible((uid, sprite), !hide);
        }
    }

    private static Vector2 WallDirection(Vector2 pixels)
    {
        var x = MathF.Abs(pixels.X) >= WallPixels ? MathF.Sign(pixels.X) : 0;
        var y = MathF.Abs(pixels.Y) >= WallPixels ? MathF.Sign(pixels.Y) : 0;
        return new Vector2(x, y);
    }
}
