using Content.Shared.EntityEffects;

namespace Content.Shared._VG.Body;

/// <summary>
///     Drops vg13 limbs off a vg body, as SS14's <c>RemoveOrgans</c> drops SS14 hands (vg13 droplimb()).
/// </summary>
public sealed partial class VgDropLimbsEntityEffectSystem : EntityEffectSystem<VgBodyComponent, VgDropLimbs>
{
    [Dependency] private SharedVgBodySystem _body = default!;

    protected override void Effect(Entity<VgBodyComponent> entity, ref EntityEffectEvent<VgDropLimbs> args)
    {
        var dropped = 0;
        foreach (var id in args.Effect.Limbs)
        {
            if (args.Effect.MaxCount is { } max && dropped >= max)
                break;

            if (!entity.Comp.Limbs.TryGetValue(id, out var limb) || !limb.IsExisting)
                continue;

            _body.DropLimb(entity, limb, true, message: false);
            dropped++;
        }
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class VgDropLimbs : EntityEffectBase<VgDropLimbs>
{
    /// <summary>vg13 limb ids (l_hand, r_hand...), in the order they're tried.</summary>
    [DataField(required: true)]
    public List<string> Limbs = new();

    [DataField]
    public int? MaxCount;
}

/// <summary>
///     Takes vg13 internal organs out of a vg body, onto the floor or gone (vg13 remove_internal_organ()).
/// </summary>
public sealed partial class VgRemoveOrgansEntityEffectSystem : EntityEffectSystem<VgBodyComponent, VgRemoveOrgans>
{
    [Dependency] private SharedVgBodySystem _body = default!;

    protected override void Effect(Entity<VgBodyComponent> entity, ref EntityEffectEvent<VgRemoveOrgans> args)
    {
        foreach (var id in args.Effect.Organs)
        {
            if (!entity.Comp.Organs.TryGetValue(id, out var organ))
                continue;

            if (args.Effect.Delete)
            {
                entity.Comp.Organs.Remove(id);
                Dirty(entity);
            }
            else
            {
                _body.RemoveOrgan(entity, organ, null);
            }
        }
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class VgRemoveOrgans : EntityEffectBase<VgRemoveOrgans>
{
    /// <summary>vg13 organ ids (heart, lungs...).</summary>
    [DataField(required: true)]
    public List<string> Organs = new();

    /// <summary>Gone, rather than dropped on the floor.</summary>
    [DataField]
    public bool Delete;
}
