using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Robust.Shared.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 REM (REAGENTS_EFFECT_MULTIPLIER), which most reagent effects are written in terms of.
/// </summary>
public static class VgChemistry
{
    public const float Rem = 0.5f;

    /// <summary>
    ///     vg13 /datum/reagent/ethanol and its subtypes: the reagents with a <see cref="VgEthanol"/> effect.
    /// </summary>
    /// <summary>vg13 CHEMFLAG_NOTREMOVABLE.</summary>
    public static bool NotRemovable(IPrototypeManager proto, string reagent)
    {
        return proto.TryIndex<VgReagentPrototype>(reagent, out var vg) && vg.NotRemovable;
    }

    public static bool IsEthanol(IPrototypeManager proto, string reagent)
    {
        return proto.TryIndex<VgReagentPrototype>(reagent, out var vg) && vg.Effects.Any(e => e is VgEthanol);
    }

    /// <summary>
    ///     vg13 ethanol common_tick: the Life() ticks of every alcohol in the body, added up.
    /// </summary>
    public static int EthanolTicks(IEntityManager entMan, EntityUid uid, IReadOnlyList<string> contents)
    {
        if (!entMan.TryGetComponent<VgMetabolismComponent>(uid, out var metabolism))
            return 0;

        var proto = IoCManager.Resolve<IPrototypeManager>();
        var ticks = 0;
        foreach (var reagent in contents)
        {
            // Ticks count this one already; vg13 effects see the count from before it.
            if (IsEthanol(proto, reagent) && metabolism.Ticks.TryGetValue(reagent, out var tick))
                ticks += Math.Max(0, tick - 1);
        }

        return ticks;
    }
}

/// <summary>
///     vg13 heal_organ_damage(brute, burn): heals limbs, or the mob's damage totals if it has no vg body.
///     Amounts are multiples of REM.
/// </summary>
public sealed partial class VgHealOrgan : VgReagentEffect
{
    [DataField]
    public float Brute;

    [DataField]
    public float Burn;

    public override void Apply(VgReagentArgs args)
    {
        var brute = Brute * VgChemistry.Rem;
        var burn = Burn * VgChemistry.Rem;

        if (args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
        {
            args.System<SharedVgBodySystem>().HealOverallDamage((args.Target, body), brute, burn);
            return;
        }

        var spec = new DamageSpecifier();
        spec.DamageDict["Brute"] = -brute;
        spec.DamageDict["Burn"] = -burn;
        args.System<DamageableSystem>().TryChangeDamage(args.Target, spec, true, false);
    }
}

/// <summary>
///     vg13 adjustToxLoss/adjustOxyLoss/adjustCloneLoss. Negative heals; the amount is a multiple of REM.
/// </summary>
public sealed partial class VgAdjustDamage : VgReagentEffect
{
    /// <summary>
    ///     "Toxin", "Oxygen" or "Clone".
    /// </summary>
    [DataField(required: true)]
    public string Type = string.Empty;

    [DataField(required: true)]
    public float Amount;

    /// <summary>
    ///     Not multiplied by REM, for the effects vg13 writes as a flat number.
    /// </summary>
    [DataField]
    public bool Flat;

    /// <summary>
    ///     Added to <see cref="Amount"/> for each tick the reagent has been in the body (chloral hydrate's
    ///     <c>toxloss += tick - 50</c> is amount -50, per tick 1).
    /// </summary>
    [DataField]
    public float PerTick;

    public override void Apply(VgReagentArgs args)
    {
        var amount = Amount + PerTick * args.Tick;
        var spec = new DamageSpecifier();
        spec.DamageDict[Type] = Flat ? amount : amount * VgChemistry.Rem;
        args.System<DamageableSystem>().TryChangeDamage(args.Target, spec, true, false);
    }
}

/// <summary>
///     vg13 adjustBrainLoss. Negative heals; the amount is a multiple of REM.
/// </summary>
public sealed partial class VgAdjustBrainLoss : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        args.System<SharedVgBodySystem>().AdjustBrainLoss(args.Target, Amount * VgChemistry.Rem);
    }
}

/// <summary>
///     Inaprovaline's <c>if(M.losebreath >= 10) M.losebreath = max(10, M.losebreath - 5)</c>.
/// </summary>
public sealed partial class VgEaseLoseBreath : VgReagentEffect
{
    [DataField]
    public int Floor = 10;

    [DataField]
    public int Amount = 5;

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        var current = status.GetLoseBreath(args.Target);
        if (current >= Floor)
            status.AddLoseBreath(args.Target, Math.Max(Floor, current - Amount) - current);
    }
}

/// <summary>
///     vg13 <c>holder.remove_reagents(list, amount)</c>: purges other reagents from the body. Amount is a multiple of REM.
/// </summary>
public sealed partial class VgRemoveReagents : VgReagentEffect
{
    [DataField(required: true)]
    public List<string> Reagents = new();

    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        foreach (var reagent in Reagents)
        {
            args.RemoveReagent(reagent, Amount * VgChemistry.Rem);
        }
    }
}

/// <summary>
///     Asks for a mob's body temperature, in kelvin. Answered server-side, where temperature lives; reagent effects run
///     there too, but the prototype that names them has to load on the client.
/// </summary>
[ByRefEvent]
public record struct VgGetBodyTemperatureEvent(float? Temperature = null);

/// <summary>
///     Cryoxadone and clonexadone: heal everything, but only when the body is cold enough (below 170 K, twice as well
///     below 95 K). <see cref="Amount"/> is vg13's flat number per damage type.
/// </summary>
public sealed partial class VgCryoHeal : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgGetBodyTemperatureEvent();
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
        if (ev.Temperature is not { } temperature || temperature >= 170)
            return;

        var amount = Amount * (temperature < 95 ? 2 : 1);

        var spec = new DamageSpecifier();
        spec.DamageDict["Clone"] = -amount;
        spec.DamageDict["Oxygen"] = -amount;
        spec.DamageDict["Toxin"] = -amount;
        args.System<DamageableSystem>().TryChangeDamage(args.Target, spec, true, false);

        if (args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
        {
            args.System<SharedVgBodySystem>().HealOverallDamage((args.Target, body), amount, amount);
            return;
        }

        var wounds = new DamageSpecifier();
        wounds.DamageDict["Brute"] = -amount;
        wounds.DamageDict["Burn"] = -amount;
        args.System<DamageableSystem>().TryChangeDamage(args.Target, wounds, true, false);
    }
}

/// <summary>
///     vg13 <c>pain_numb = max(ticks, pain_numb)</c> (oxycodone).
/// </summary>
public sealed partial class VgNumbPain : VgReagentEffect
{
    [DataField]
    public int Ticks = 5;

    /// <summary>
    ///     vg13 <c>pain_shock_stage -= 3</c>, so shock clears quickly once the oxycodone runs out.
    /// </summary>
    [DataField]
    public int ShockStage = -3;

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        status.NumbPain(args.Target, Ticks);
        status.AdjustShockStage(args.Target, ShockStage);
    }
}

/// <summary>
///     Tramadol's <c>if(pain_level &lt; BASE_CARBON_PAIN_RESIST) pain_shock_stage--</c>: shock recovers faster once the
///     pain is under control.
/// </summary>
public sealed partial class VgSpeedShockRecovery : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        if (status.GetPainLevel(args.Target) < 80)
            status.AdjustShockStage(args.Target, -1);
    }
}

public enum VgStatusKind
{
    Jitter,
    Druggy,
    Drowsiness,
    Blur,
    Paralyse,
    Stun,
    Knockdown,
    Dizzy,
    Confused,
    Slur,
    Sleep,
    Hallucination,
    Stutter,
    Mute,
}

/// <summary>
///     vg13 dylovene's and synaptizine's lucidity: <c>hallucination = max(0, hallucination - x * lucidmod)</c>, three
///     times as strong asleep and twice lying down. Amounts are multiples of REM unless flat.
/// </summary>
public sealed partial class VgLucidity : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    [DataField]
    public bool Flat;

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        var lucid = status.IsAsleep(args.Target) ? 3 : args.System<Content.Shared.Standing.StandingStateSystem>().IsDown(args.Target) ? 2 : 1;
        status.AddHallucination(args.Target, -(Flat ? Amount : Amount * VgChemistry.Rem) * lucid);
    }
}

/// <summary>
///     vg13 <c>organ.damage += x</c> on one internal organ, without the messages (sleep toxin's heart).
/// </summary>
public sealed partial class VgDamageOrgan : VgReagentEffect
{
    [DataField(required: true)]
    public string Organ = string.Empty;

    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        var body = args.System<SharedVgBodySystem>();
        if (args.EntityManager.TryGetComponent<VgBodyComponent>(args.Target, out var comp) && body.TryGetOrgan((args.Target, comp), Organ, out var organ))
            body.TakeOrganDamage((args.Target, comp), organ, Amount, silent: true);
    }
}

/// <summary>
///     vg13 <c>M.Jitter(x)</c>, <c>M.druggy = max(M.druggy, x)</c> and <c>M.drowsyness = max(M.drowsyness, x)</c>:
///     the status lasts at least <see cref="Ticks"/> Life() ticks. With <see cref="Add"/> the ticks are added instead
///     (negative to take them away).
/// </summary>
public sealed partial class VgStatusEffect : VgReagentEffect
{
    [DataField(required: true)]
    public VgStatusKind Kind;

    [DataField(required: true)]
    public float Ticks;

    [DataField]
    public bool Add;

    /// <summary>
    ///     For hallucination, which otherwise adds: <c>hallucination = max(hallucination, x)</c> (Bad Touch).
    /// </summary>
    [DataField]
    public bool AtLeast;

    /// <summary>
    ///     vg13 <c>if (M.hallucination &lt; x) M.hallucination += y</c> (the incenses): only while the status is under
    ///     this many ticks, and then <see cref="Ticks"/> are added. Hallucination, slurring and blur.
    /// </summary>
    [DataField]
    public float? Below;

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        if (Below is { } below)
        {
            var comp = args.EntityManager.GetComponentOrNull<VgStatusComponent>(args.Target);
            if (comp == null)
                return;

            switch (Kind)
            {
                case VgStatusKind.Hallucination when status.GetHallucination(args.Target) < below:
                    status.AddHallucination(args.Target, Ticks);
                    break;
                case VgStatusKind.Slur when comp.Slurring < below:
                    status.AddSlurring(args.Target, Ticks);
                    break;
                case VgStatusKind.Blur when comp.EyeBlurry < below:
                    status.AdjustBlur(args.Target, Ticks);
                    break;
            }

            return;
        }

        switch (Kind)
        {
            case VgStatusKind.Jitter:
                status.Jitter(args.Target, Ticks);
                break;
            case VgStatusKind.Druggy:
                status.Druggy(args.Target, Ticks);
                break;
            case VgStatusKind.Drowsiness:
                var current = args.EntityManager.GetComponentOrNull<VgStatusComponent>(args.Target)?.Drowsiness ?? 0;
                status.AdjustDrowsiness(args.Target, Add ? (int) Ticks : Math.Max(0, (int) Ticks - current));
                break;
            case VgStatusKind.Blur:
                if (Add)
                    status.AdjustBlur(args.Target, Ticks);
                else
                    status.Blur(args.Target, Ticks);
                break;
            case VgStatusKind.Paralyse:
                status.Paralyse(args.Target, Ticks);
                break;
            case VgStatusKind.Stun:
                if (Add)
                    status.AddStun(args.Target, Ticks);
                else
                    status.Stun(args.Target, Ticks);
                break;
            case VgStatusKind.Knockdown:
                status.Knockdown(args.Target, Ticks);
                break;
            case VgStatusKind.Dizzy:
                if (Add)
                    status.AddDizziness(args.Target, Ticks);
                else
                    status.Dizzy(args.Target, Ticks);
                break;
            case VgStatusKind.Confused:
                if (Add)
                    status.AddConfused(args.Target, Ticks);
                else
                    status.Confuse(args.Target, Ticks);
                break;
            case VgStatusKind.Hallucination:
                status.AddHallucination(args.Target, AtLeast ? MathF.Max(0, Ticks - status.GetHallucination(args.Target)) : Ticks);
                break;
            case VgStatusKind.Sleep:
                if (Add)
                    status.AddSleeping(args.Target, Ticks);
                else
                    status.Sleep(args.Target, Ticks);
                break;
            case VgStatusKind.Slur:
                status.Slur(args.Target, Ticks);
                break;
            case VgStatusKind.Stutter:
                status.Stutter(args.Target, Ticks);
                break;
            case VgStatusKind.Mute:
                status.Mute(args.Target, Ticks);
                break;
        }
    }
}

/// <summary>
///     vg13 <c>M.radiation = max(M.radiation - x * REM, 0)</c> (hyronalin, arithrazine) and radium's
///     <c>apply_radiation(x * REM, RAD_INTERNAL)</c>. Negative treats radiation; the amount is a multiple of REM.
/// </summary>
public sealed partial class VgAdjustRadiation : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        args.System<VgRadiationSystem>().Add(args.Target, Amount * VgChemistry.Rem);
    }
}

/// <summary>
///     vg13 <c>M.vomit()</c>.
/// </summary>
public sealed partial class VgVomit : VgReagentEffect
{
    /// <summary>
    ///     vg13 <c>vomit(0, 1)</c>: at once, without the retching first (Suicide).
    /// </summary>
    [DataField]
    public bool Instant;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgVomitEvent(Instant);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

/// <summary>
///     Peridaxon's and imidazoline's <c>organ.damage = max(0, organ.damage - x)</c> over internal organs. Amounts are
///     flat, as vg13 writes them.
/// </summary>
public sealed partial class VgHealInternalOrgans : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    /// <summary>
    ///     Only organs inside this limb (peridaxon: the chest).
    /// </summary>
    [DataField]
    public string? Parent;

    /// <summary>
    ///     Only this organ (imidazoline: the eyes).
    /// </summary>
    [DataField]
    public string? Organ;

    /// <summary>
    ///     vg13 <c>!E.robotic</c>.
    /// </summary>
    [DataField]
    public bool SkipRobotic;

    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
            return;

        var system = args.System<SharedVgBodySystem>();
        foreach (var organ in body.Organs.Values)
        {
            if (Parent != null && organ.Parent != Parent || Organ != null && organ.Id != Organ)
                continue;

            if (SkipRobotic && organ.Robotic != 0)
                continue;

            system.HealOrganDamage((args.Target, body), organ, Amount);
        }
    }
}

/// <summary>
///     Activated charcoal's <c>on_mob_life</c>: a 5% chance to vomit instead of anything else, otherwise every other
///     reagent in the body (bar charcoal and blood) loses 15 * REM, or the charcoal itself is used up if there was
///     nothing to remove. Heals 2 * REM toxin damage.
/// </summary>
public sealed partial class VgActivatedCharcoal : VgReagentEffect
{
    [DataField]
    public float VomitChance = 5;

    [DataField]
    public List<string> Keep = new() { "charcoal", "blood" };

    public override void Apply(VgReagentArgs args)
    {
        if (System.Random.Shared.NextDouble() * 100 < VomitChance)
        {
            var ev = new VgVomitEvent();
            args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
            return;
        }

        var found = false;
        var proto = IoCManager.Resolve<IPrototypeManager>();
        foreach (var reagent in args.Contents)
        {
            if (Keep.Contains(reagent) || VgChemistry.NotRemovable(proto, reagent))
                continue;

            args.RemoveReagent(reagent, 15 * VgChemistry.Rem);
            found = true;
        }

        if (!found)
            args.RemoveReagent(args.Reagent, args.Volume.Float());

        var spec = new DamageSpecifier();
        spec.DamageDict["Toxin"] = -2 * VgChemistry.Rem;
        args.System<DamageableSystem>().TryChangeDamage(args.Target, spec, true, false);
    }
}

/// <summary>
///     Asks the body to move its temperature towards <see cref="Target"/> by up to <see cref="Rate"/> kelvin.
///     Answered server-side, where temperature lives.
/// </summary>
[ByRefEvent]
public record struct VgMoveBodyTemperatureEvent(float Target, float Rate, bool WarmOnly = false, bool CoolOnly = false);

/// <summary>
///     Leporazine's pull towards 310 K, in vg13 as <c>40 * TEMPERATURE_DAMAGE_COEFFICIENT</c> per Life() tick.
/// </summary>
public sealed partial class VgMoveBodyTemperature : VgReagentEffect
{
    [DataField]
    public float Target = 310;

    [DataField]
    public float Rate = 60;

    /// <summary>
    ///     Only warms up to <see cref="Target"/>, never cools (sbiten's <c>if(bodytemperature &lt; x)</c>).
    /// </summary>
    [DataField]
    public bool WarmOnly;

    /// <summary>
    ///     Only cools down to <see cref="Target"/>, never warms (mint's <c>if(bodytemperature &gt; 310)</c>).
    /// </summary>
    [DataField]
    public bool CoolOnly;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgMoveBodyTemperatureEvent(Target, Rate, WarmOnly, CoolOnly);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

/// <summary>
///     Lipozine's <c>M.overeatduration = 0</c>.
/// </summary>
public sealed partial class VgResetOvereat : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        args.System<VgNutritionSystem>().ResetOvereat(args.Target);
    }
}

/// <summary>
///     vg13 ethanol on_mob_life(): every alcohol in the body adds its ticks together, and past each threshold the drinker
///     slurs, gets confused, sees blurry and finally passes out with a hurting liver. Each alcohol also makes you a little
///     dizzier every tick.
/// </summary>
public sealed partial class VgEthanol : VgReagentEffect
{
    [DataField]
    public float Dizzy = 3;

    [DataField]
    public float Slur = 3;

    [DataField]
    public float Confused = 2;

    [DataField]
    public int SlurStart = 65;

    [DataField]
    public int ConfusedStart = 130;

    [DataField]
    public int BlurStart = 260;

    [DataField]
    public int PassOut = 450;

    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        var commonTick = VgChemistry.EthanolTicks(args.EntityManager, args.Target, args.Contents);

        // vg13 sober_str: the sober gene (M_SOBER) makes it harder to get drunk.
        var sober = Content.Shared._VG.Genetics.VgMutations.Has(args.EntityManager, args.Target, Content.Shared._VG.Genetics.VgMutations.Sober) ? 2 : 1;
        var tick = args.Tick / sober;

        // vg13 AdjustDizzy(standard_dizzy_reduce + dizzy_adj): it outpaces the tick's own reduction by dizzy_adj.
        status.AddDizziness(args.Target, VgStatusSystem.DizzyReduce + Dizzy);

        if (commonTick >= SlurStart && tick < PassOut)
        {
            if (!status.IsSlurring(args.Target))
                status.Slur(args.Target, 1);
            status.AddSlurring(args.Target, Slur / sober);
        }

        if (commonTick >= ConfusedStart && System.Random.Shared.NextDouble() < 0.33)
        {
            if (status.GetConfused(args.Target) <= 0)
                status.Confuse(args.Target, 1);
            status.AddConfused(args.Target, Confused / sober);
        }

        if (commonTick >= BlurStart)
            status.Blur(args.Target, 10f / sober);

        if (commonTick < PassOut)
            return;

        status.Paralyse(args.Target, 20f / sober);
        var drowsiness = args.EntityManager.GetComponentOrNull<VgStatusComponent>(args.Target)?.Drowsiness ?? 0;
        if (drowsiness < 30 / sober)
            status.AdjustDrowsiness(args.Target, 30 / sober - drowsiness);

        var body = args.System<SharedVgBodySystem>();
        var tox = 0.5f;
        if (args.EntityManager.TryGetComponent<VgBodyComponent>(args.Target, out var comp) &&
            body.TryGetOrgan((args.Target, comp), VgOrgans.Liver, out var liver))
        {
            body.TakeOrganDamage((args.Target, comp), liver, 0.05f, silent: true);
        }
        else
        {
            tox += 5;
        }

        new VgAdjustDamage { Type = "Toxin", Amount = tox, Flat = true }.Apply(args);
    }
}

/// <summary>
///     vg13 ethylredoxrazine: sobers you up (no slurring, dizziness, drowsiness, stuttering or confusion) and turns
///     <see cref="Amount"/> times REM of the alcohol in you into water each tick.
/// </summary>
public sealed partial class VgSoberUp : VgReagentEffect
{
    [DataField]
    public float Amount = 2;

    public override void Apply(VgReagentArgs args)
    {
        args.System<VgStatusSystem>().SoberUp(args.Target);

        var proto = IoCManager.Resolve<IPrototypeManager>();
        var remaining = Amount * VgChemistry.Rem;
        foreach (var reagent in args.Contents)
        {
            if (remaining <= 0)
                break;
            if (!VgChemistry.IsEthanol(proto, reagent))
                continue;

            var removed = MathF.Min(remaining, args.Quantity?.Invoke(reagent) ?? 0);
            if (removed <= 0)
                continue;

            args.RemoveReagent(reagent, removed);
            args.AddReagent?.Invoke("Water", removed);
            remaining -= removed;
        }
    }
}
