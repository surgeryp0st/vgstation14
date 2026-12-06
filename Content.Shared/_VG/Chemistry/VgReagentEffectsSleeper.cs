using Content.Shared._VG.Body;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.Containers;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 soporific rejuvenant (stoxin2): slows suffocation and makes you drowsy anywhere, but only puts you to sleep
///     and heals you in a sleeper or below 170 K, after 10 Life() ticks of it. Out of both, the count drops back to 5.
/// </summary>
public sealed partial class VgSoporificRejuvenant : VgReagentEffect
{
    /// <summary>
    ///     vg13: the temperature cryoxadone works at.
    /// </summary>
    [DataField]
    public float ColdEnough = 170;

    public override void Apply(VgReagentArgs args)
    {
        var entMan = args.EntityManager;
        var target = args.Target;
        var status = args.System<VgStatusSystem>();

        var loseBreath = status.GetLoseBreath(target);
        if (loseBreath >= 10)
            status.AddLoseBreath(target, Math.Max(10, loseBreath - 10) - loseBreath);

        if (args.Tick <= 5)
            status.Blur(target, 10);
        else if (entMan.TryGetComponent<VgStatusComponent>(target, out var comp) && comp.Drowsiness < 10)
            status.AdjustDrowsiness((target, comp), 10 - comp.Drowsiness);

        var inSleeper = args.System<SharedContainerSystem>().TryGetContainingContainer(target, out var container) &&
                        entMan.HasComponent<VgSleeperComponent>(container.Owner);
        var cold = entMan.TryGetComponent<TemperatureComponent>(target, out var temperature) &&
                   temperature.Temperature < ColdEnough;

        if (!inSleeper && !cold)
        {
            // The stored count is already past this tick (vg13 counts it after on_mob_life()), so min(tick, 5) and
            // vg13's increment leave 6.
            if (args.Tick > 5 && entMan.TryGetComponent<VgMetabolismComponent>(target, out var metabolism))
                metabolism.Ticks[args.Reagent] = 6;
            return;
        }

        if (args.Tick < 10)
            return;

        status.Sleep(target, 15);

        var damageable = args.System<DamageableSystem>();
        var oxygen = damageable.GetAllDamage(target).DamageDict.GetValueOrDefault("Oxygen");
        var spec = new DamageSpecifier();
        spec.DamageDict["Oxygen"] = -oxygen;
        spec.DamageDict["Toxin"] = -VgChemistry.Rem;
        damageable.TryChangeDamage(target, spec, true, false);

        if (entMan.TryGetComponent<VgBodyComponent>(target, out var body))
            args.System<SharedVgBodySystem>().HealOverallDamage((target, body), VgChemistry.Rem, VgChemistry.Rem);

        status.ClearStuns(target);
        status.Settle(target);
    }
}
