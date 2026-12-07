// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Shared._VG.Disease;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._VG.Disease;

/// <summary>
///     vg13 pathogen_hud.dm: with science goggles switched on, pathogens show as marks over what carries them, and the
///     view takes the goggles' purple tint. The marks are only on this client while the server says the mob sees them.
/// </summary>
public sealed class VgPathogenHudOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly InventorySystem _inventory;
    private readonly SharedTransformSystem _transform;
    private readonly SharedContainerSystem _container;
    private readonly SpriteSystem _sprite;
    private readonly ShaderInstance _unshaded;
    private readonly ShaderInstance _multiply;

    private static readonly ResPath Effects = new("/Textures/_VG/effects/effects.rsi");
    private static readonly ResPath Big = new("/Textures/_VG/effects/96x96.rsi");
    private static readonly SpriteSpecifier Contact = new SpriteSpecifier.Rsi(Effects, "pathogen_contact");
    private static readonly SpriteSpecifier Blood = new SpriteSpecifier.Rsi(Effects, "pathogen_blood");
    private static readonly SpriteSpecifier Airborne = new SpriteSpecifier.Rsi(Big, "pathogen_airborne");

    /// <summary>
    ///     vg13 /obj/abstract/screen/fullscreen/science: screen1.dmi "science" (rgb 102, 0, 101 at alpha 100 of 255),
    ///     multiplied over the view.
    /// </summary>
    private static readonly Color Tint = Color.InterpolateBetween(Color.White, new Color(102, 0, 101), 100 / 255f);

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV | OverlaySpace.WorldSpace;

    public VgPathogenHudOverlay()
    {
        IoCManager.InjectDependencies(this);
        _inventory = _entMan.System<InventorySystem>();
        _transform = _entMan.System<SharedTransformSystem>();
        _container = _entMan.System<SharedContainerSystem>();
        _sprite = _entMan.System<SpriteSystem>();
        _unshaded = _proto.Index<ShaderPrototype>("unshaded").Instance();
        _multiply = _proto.Index<ShaderPrototype>("VgMultiply").Instance();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // Only the player's own view: not cameras, photos or the like.
        if (_player.LocalEntity is not { } mob || args.Viewport.Eye != _entMan.GetComponentOrNull<EyeComponent>(mob)?.Eye)
            return false;
        return _inventory.TryGetSlotEntity(mob, "eyes", out var eyes)
               && _entMan.TryGetComponent<VgPathogenHudComponent>(eyes, out var hud) && hud.On;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;

        if (args.Space == OverlaySpace.WorldSpace)
        {
            handle.UseShader(_multiply);
            handle.DrawRect(args.WorldBounds, Tint);
            handle.UseShader(null);
            return;
        }

        var rotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        handle.UseShader(_unshaded);
        var query = _entMan.EntityQueryEnumerator<VgPathogenMarkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mark, out var xform))
        {
            if (xform.MapID != args.MapId || _container.IsEntityInContainer(uid))
                continue;
            var pos = _transform.GetWorldPosition(xform);
            var texture = _sprite.Frame0(mark.Kind switch
            {
                VgPathogenMark.Blood => Blood,
                VgPathogenMark.Airborne => Airborne,
                _ => Contact,
            });
            var size = (Vector2) texture.Size / EyeManager.PixelsPerMeter;
            if (!args.WorldAABB.Intersects(Box2.CenteredAround(pos, size)))
                continue;

            handle.SetTransform(Matrix3Helpers.CreateTransform(pos, -rotation));
            handle.DrawTextureRect(texture, Box2.CenteredAround(Vector2.Zero, size));
        }
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }
}
