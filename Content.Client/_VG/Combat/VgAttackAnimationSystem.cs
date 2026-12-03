using System.Numerics;
using Content.Shared._VG.CCVar;
using Content.Shared._VG.Combat;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's do_attack_animation() (code/game/atoms_movable.dm), drawn as this player's "Attack animations" setting
///     says (vg13's preference, <see cref="VgCCVars.AttackAnimation"/>):
///     <list type="bullet">
///         <item>item (vg13's default): a copy of the tool (a fist for an unarmed attack) at alpha 128, on the target, starts half a tile off it on the
///         attacker's side and slides onto it over 3 deciseconds, then goes.</item>
///         <item>person: the attacker's sprite moves 3 pixels towards the target over a decisecond and back over
///         another.</item>
///     </list>
/// </summary>
public sealed class VgAttackAnimationSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string PersonKey = "vg-attack-person";
    private const string ItemKey = "vg-attack-item";

    /// <summary>
    ///     vg13 3 * PIXEL_MULTIPLIER pixels, of a 32-pixel tile.
    /// </summary>
    private const float PersonShift = 3f / 32f;

    /// <summary>
    ///     A client-side effect that only draws and despawns on its own (TimedDespawn).
    /// </summary>
    private const string ItemImage = "WeaponArcStatic";

    /// <summary>vg13 /mob/attack_icon() and /mob/living/carbon/human/attack_icon(): the "default" fist.</summary>
    private static readonly SpriteSpecifier UnarmedIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_VG/mob/attackanims.rsi"), "default");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<VgAttackAnimationEvent>(OnAttackAnimation);
    }

    private void OnAttackAnimation(VgAttackAnimationEvent ev)
    {
        if (!TryGetEntity(ev.Attacker, out var attacker) || !TryGetEntity(ev.Target, out var target) ||
            !TryGetEntity(ev.Tool, out var tool) || attacker == target)
        {
            return;
        }

        // vg13 get_dir(src, target), worked out on the server: here the attacker may still be gliding between tiles.
        var direction = ev.Direction;

        switch (_cfg.GetCVar(VgCCVars.AttackAnimation))
        {
            case "person":
                PersonAnimation(attacker.Value, direction);
                break;
            case "none":
                break;
            default:
                ItemAnimation(target.Value, tool.Value, tool == attacker, direction);
                break;
        }
    }

    private void PersonAnimation(EntityUid attacker, Vector2 direction)
    {
        if (!HasComp<SpriteComponent>(attacker))
            return;

        _animation.Stop(attacker, PersonKey);
        _animation.Play(attacker, new Animation
        {
            Length = TimeSpan.FromSeconds(0.2),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0f),
                        new AnimationTrackProperty.KeyFrame(direction * PersonShift, 0.1f),
                        new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0.1f),
                    },
                },
            },
        }, PersonKey);
    }

    private void ItemAnimation(EntityUid target, EntityUid tool, bool unarmed, Vector2 direction)
    {
        SpriteComponent? toolSprite = null;
        if (!unarmed && !TryComp(tool, out toolSprite))
            return;

        // item.loc = target: it's on the target and goes where the target goes.
        var image = Spawn(ItemImage, new EntityCoordinates(target, Vector2.Zero));
        if (!TryComp(image, out SpriteComponent? imageSprite))
            return;

        // Upright, as vg13 images are, whichever way the target faces.
        _transform.SetWorldRotation(image, Angle.Zero);

        // A mob's attack_icon() is attackanims.dmi's fist, not the mob itself.
        if (toolSprite == null)
            _sprite.LayerSetSprite((image, imageSprite), 0, UnarmedIcon);
        else
            _sprite.CopySprite((tool, toolSprite), (image, imageSprite));
        var color = imageSprite.Color.WithAlpha(128 / 255f);
        _sprite.SetColor((image, imageSprite), color);

        // pixel_x = target.pixel_x - horizontal * 0.5 * WORLD_ICON_SIZE, animated to target.pixel_x over 3 ticks.
        _animation.Play(image, new Animation
        {
            Length = TimeSpan.FromSeconds(0.3),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(-direction * 0.5f, 0f),
                        new AnimationTrackProperty.KeyFrame(Vector2.Zero, 0.3f),
                    },
                },
                // Gone after the slide (vg13 takes the image away).
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Previous,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(color, 0f),
                        new AnimationTrackProperty.KeyFrame(color.WithAlpha(0f), 0.3f),
                    },
                },
            },
        }, ItemKey);
    }
}
