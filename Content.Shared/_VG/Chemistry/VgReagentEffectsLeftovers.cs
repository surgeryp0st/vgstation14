using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Administration.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 adminordrazine's status reset: <c>hallucination = eye_blurry = eye_blind = silent = dizziness = drowsyness
///     = stuttering = confused = sleeping = 0</c>, SetKnockdown/SetStunned/SetParalysis(0) and remove_jitter().
/// </summary>
public sealed partial class VgClearStatuses : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        status.ClearStuns(args.Target);
        status.Settle(args.Target);
        status.SoberUp(args.Target);
        status.WakeUp(args.Target);
        status.Unblind(args.Target);
        status.AdjustBlur(args.Target, -10000);
    }
}

/// <summary>
///     vg13 panacea reaction_mob(): swallowing at least 0.2 units of it rejuvenates you (vg13 rejuvenate()).
/// </summary>
public sealed partial class VgRejuvenate : EntityEffectBase<VgRejuvenate>
{
    [DataField]
    public float MinVolume = 0.2f;

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

public sealed class VgRejuvenateSystem : EntityEffectSystem<TransformComponent, VgRejuvenate>
{
    [Dependency] private RejuvenateSystem _rejuvenate = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgRejuvenate> args)
    {
        if (args.Scale >= args.Effect.MinVolume)
            _rejuvenate.PerformRejuvenate(entity.Owner);
    }
}

/// <summary>
///     vg13 degenerate calcium: heals 3 REM of brute, then with 30 or more brute on the organic limbs hardens every
///     unbroken organic bone (<c>min_broken_damage += rand(4, 8) * REM</c>, up to the limb's max damage), and with less
///     breaks a random bone now and then (33% unhurt, less the more brute there is).
/// </summary>
public sealed partial class VgDegenerateCalcium : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
            return;

        var species = args.System<Content.Shared._VG.Species.VgSpeciesSystem>().Get(args.Target);
        if (species?.NoBones == true)
            return;

        var system = args.System<SharedVgBodySystem>();
        var ent = (args.Target, body);
        system.HealOverallDamage(ent, 3 * VgChemistry.Rem, 0);

        var brute = 0f;
        foreach (var limb in body.Limbs.Values)
        {
            if (limb.IsOrganic && limb.IsExisting)
                brute += limb.BruteDamage;
        }

        var random = IoCManager.Resolve<IRobustRandom>();
        if (brute >= 30)
        {
            var popup = args.System<VgPopupSystem>();
            foreach (var limb in body.Limbs.Values)
            {
                if ((limb.Status & VgLimbStatus.Broken) != 0 || !limb.IsOrganic || limb.MinBrokenDamage >= limb.MaxDamage)
                    continue;

                limb.MinBrokenDamage += random.Next(4, 9) * VgChemistry.Rem;
                if (limb.MinBrokenDamage < limb.MaxDamage)
                    continue;

                limb.MinBrokenDamage = limb.MaxDamage;
                popup.Self(args.Target, Loc.GetString("vg-degenerate-calcium-sturdy",
                    ("limb", Loc.GetString(limb.Name)), ("sturdy", random.Prob(0.5f) ? "sturdy" : "hardy")), null);
            }
            args.EntityManager.Dirty(args.Target, body);
            return;
        }

        if (!random.Prob((100 - brute * 100 / 30) / 3 / 100))
            return;

        var limbs = new List<VgLimb>();
        foreach (var limb in body.Limbs.Values)
        {
            if (limb.IsExisting)
                limbs.Add(limb);
        }
        if (limbs.Count > 0)
            system.Fracture(ent, random.Pick(limbs));
    }
}

/// <summary>
///     vg13 equalizone: pulls brute, burn and toxin damage halfway towards their average each tick, in 0.2 steps
///     rounded up.
/// </summary>
public sealed partial class VgEqualize : VgReagentEffect
{
    [DataField]
    public float Efficacy = 0.5f;

    public override void Apply(VgReagentArgs args)
    {
        var damageable = args.System<DamageableSystem>();
        var dict = damageable.GetAllDamage(args.Target).DamageDict;
        var brute = dict.GetValueOrDefault("Brute").Float();
        var burn = dict.GetValueOrDefault("Burn").Float();
        var toxin = dict.GetValueOrDefault("Toxin").Float();
        var average = (brute + burn + toxin) / 3;
        if (average <= 0)
            return;

        float Step(float current) =>
            0.2f * MathF.Ceiling(5 * (current * (1 - Efficacy) + Efficacy * average - current));

        var spec = new DamageSpecifier();
        spec.DamageDict["Brute"] = Step(brute);
        spec.DamageDict["Burn"] = Step(burn);
        spec.DamageDict["Toxin"] = Step(toxin);
        damageable.TryChangeDamage(args.Target, spec, true, false);
    }
}

/// <summary>
///     vg13 piccolyn: a healthy mob thanks the nearest doctor in sight, then the piccolyn is gone. Answered by the
///     server's VgPiccolynSystem, which knows who's in sight and speaks.
/// </summary>
public sealed partial class VgThankDoctor : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgThankDoctorEvent(args.Reagent);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

[ByRefEvent]
public record struct VgThankDoctorEvent(string Reagent);

/// <summary>
///     vg13 <c>if(H.mind &amp;&amp; H.mind.special_role)</c> (syndicream): the effects only apply to antagonists.
/// </summary>
public sealed partial class VgIfAntagonist : VgReagentEffect
{
    [DataField]
    public List<VgReagentEffect> Effects = new();

    public override void Apply(VgReagentArgs args)
    {
        if (!args.System<Content.Shared.Mind.SharedMindSystem>().TryGetMind(args.Target, out var mind, out _) ||
            !args.System<Content.Shared.Roles.SharedRoleSystem>().MindIsAntagonist(mind))
            return;

        foreach (var effect in Effects)
        {
            effect.Apply(args);
        }
    }
}

/// <summary>
///     vg13 <c>M.nutrition += x</c> from a reagent, on top of its nutriment factor. Amount is flat.
/// </summary>
public sealed partial class VgAddNutrition : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        args.System<Content.Shared._VG.Nutrition.VgNutritionSystem>().AddNutrition(args.Target, Amount);
    }
}
