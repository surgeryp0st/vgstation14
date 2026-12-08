using Content.Server._VG.Explosion;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Random;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 reagents_explosion start(): range is <c>min(MAX_EXPLOSION_RANGE, -1 + round(amount / 3))</c>, devastation a
///     quarter of it (at most 3), heavy half (at most 5), light all of it (at most 7).
/// </summary>
public sealed partial class VgReagentExplosionSystem : EntityEffectSystem<TransformComponent, VgReagentExplosion>
{
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    ///     vg13 MAX_EXPLOSION_RANGE.
    /// </summary>
    private const int MaxRange = 14;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgReagentExplosion> args)
    {
        Explode((entity.Owner, entity.Comp), MathF.Round(args.Scale * args.Effect.PerUnit));
    }

    /// <summary>vg13 reagents_explosion set_up(amount) and start() at an entity.</summary>
    public void Explode(Entity<TransformComponent?> entity, float amount)
    {
        if (!Resolve(entity, ref entity.Comp))
            return;

        var coords = _transform.GetMapCoordinates(entity.Owner, entity.Comp);

        if (amount <= 2)
        {
            _popup.PopupCoordinates(Loc.GetString("vg-reagent-explosion-small"), _transform.GetMoverCoordinates(entity.Owner), PopupType.MediumCaution);

            _mobs.Clear();
            _lookup.GetEntitiesInRange(coords, 1.5f, _mobs);
            foreach (var mob in _mobs)
            {
                if (!_random.Prob(Math.Clamp(0.5f * amount, 0, 1)))
                    continue;

                var ticks = _random.Next(1, 6);
                _status.Knockdown(mob, ticks);
                _status.Stun(mob, ticks);
                _popup.PopupEntity(Loc.GetString("vg-reagent-explosion-knockdown"), mob, mob, PopupType.MediumCaution);
            }

            return;
        }

        var range = Math.Min(MaxRange, -1 + (int) MathF.Round(amount / 3));
        var devastation = (int) MathF.Round(MathF.Min(3, range * 0.25f));
        var heavy = (int) MathF.Round(MathF.Min(5, range * 0.5f));
        var light = Math.Min(7, range);
        _explosion.Explode(coords, devastation, heavy, light, entity.Owner);
    }
}
