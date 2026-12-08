using System.Numerics;
using Content.Shared._VG.Kitchen;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Utility;

namespace Content.Client._VG.Kitchen;

/// <summary>
///     vg13 /obj/abstract/screen/fullscreen/blurry (screen1.dmi "blurry", tiled over the whole view): what someone with
///     a pie in the face sees until it's gone.
/// </summary>
public sealed class VgPiedOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly SpriteSystem _sprite;
    private static readonly SpriteSpecifier Blurry = new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/mob/screen1_blurry.rsi"), "blurry");

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public VgPiedOverlay()
    {
        IoCManager.InjectDependencies(this);
        _sprite = _entMan.System<SpriteSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // Only the player's own view: not cameras, photos or the like.
        return _player.LocalEntity is { } mob && _entMan.HasComponent<VgPiedComponent>(mob) &&
               args.Viewport.Eye == _entMan.GetComponentOrNull<EyeComponent>(mob)?.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var texture = _sprite.Frame0(Blurry);
        var bounds = args.WorldAABB;

        // A tile of it over every tile in view.
        handle.SetTransform(Matrix3x2.Identity);
        for (var x = MathF.Floor(bounds.Left); x < bounds.Right; x++)
        for (var y = MathF.Floor(bounds.Bottom); y < bounds.Top; y++)
        {
            handle.DrawTextureRect(texture, new Box2(x, y, x + 1, y + 1));
        }
    }
}
