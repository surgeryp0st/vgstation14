using Content.Server._VG.Body;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     vg13 sacid/pacid reaction_mob(): a helmet or mask keeps acid off the face. Otherwise sulphuric acid, 30 units
///     or more, has a 15% chance to burn the head (volume × 2, up to 25) and melt the face; polytrinic acid always
///     does (volume × 4, up to 15). SS14's acid damage on the rest of the body still applies.
/// </summary>
public sealed partial class VgAcidFaceSystem : EntityEffectSystem<VgBodyComponent, VgAcidFace>
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VgBodySystem _body = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;

    protected override void Effect(Entity<VgBodyComponent> entity, ref EntityEffectEvent<VgAcidFace> args)
    {
        var target = entity.Owner;
        if (_inventory.TryGetSlotEntity(target, "head", out _) || _inventory.TryGetSlotEntity(target, "mask", out _))
            return;

        if (!entity.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.IsExisting)
            return;

        var volume = args.Scale;
        float damage;
        if (args.Effect.Polytrinic)
            damage = MathF.Min(15, volume * 4);
        else if (volume >= 30 && _random.Prob(0.15f))
            damage = MathF.Min(25, volume * 2);
        else
            return;

        var brute = new DamageSpecifier(_proto.Index<DamageTypePrototype>("Brute"), damage).WithVgZone(VgLimbs.Head);
        _damageable.TryChangeDamage(target, brute, true);
        _body.Disfigure(entity, VgDisfigureType.Burn);
        _body.AudibleScream(target);
    }
}
