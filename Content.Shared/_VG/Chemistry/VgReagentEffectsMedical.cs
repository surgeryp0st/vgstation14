using Content.Shared._VG.Body;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 <c>if(C.health &lt; config.health_threshold_crit + x)</c> (preslomite): the effects only apply while the mob's
///     health (100 minus all its damage) is below <see cref="Health"/>.
/// </summary>
public sealed partial class VgIfHealthBelow : VgReagentEffect
{
    [DataField(required: true)]
    public float Health;

    [DataField]
    public List<VgReagentEffect> Effects = new();

    public override void Apply(VgReagentArgs args)
    {
        var damage = args.System<DamageableSystem>().GetAllDamage(args.Target).GetTotal().Float();
        if (100 - damage >= Health)
            return;

        foreach (var effect in Effects)
        {
            effect.Apply(args);
        }
    }
}

/// <summary>
///     vg13 morathial: <c>W.heal_damage(x, TRUE)</c> on every wound of every limb, internal bleeding by
///     <see cref="Internal"/>.
/// </summary>
public sealed partial class VgHealWounds : VgReagentEffect
{
    [DataField(required: true)]
    public float Amount;

    [DataField]
    public float Internal;

    public override void Apply(VgReagentArgs args)
    {
        if (args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
            args.System<SharedVgBodySystem>().HealEveryWound((args.Target, body), Amount, Internal);
    }
}

/// <summary>
///     vg13 stabilizine: <c>temp.clamp_wounds()</c> on every bleeding limb.
/// </summary>
public sealed partial class VgClampBleeding : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body))
            return;

        var system = args.System<SharedVgBodySystem>();
        foreach (var limb in body.Limbs.Values)
        {
            if ((limb.Status & VgLimbStatus.Bleeding) != 0)
                system.ClampWounds((args.Target, body), limb);
        }
    }
}

/// <summary>
///     vg13 <c>H.custom_pain(message, flash_strength, scream)</c>.
/// </summary>
public sealed partial class VgPain : VgReagentEffect
{
    [DataField(required: true)]
    public LocId Message;

    [DataField]
    public bool Strong;

    [DataField]
    public bool Scream;

    public override void Apply(VgReagentArgs args)
    {
        args.System<VgStatusSystem>().CustomPain(args.Target, Loc.GetString(Message), null, Strong);
        if (Scream && args.EntityManager.HasComponent<VgBodyComponent>(args.Target))
            args.System<SharedVgBodySystem>().ScreamPredicted(args.Target, null);
    }
}

/// <summary>
///     vg13 <c>M.say("*cough")</c> and <c>M.emote(pick(...))</c>: the mob does an emote, SS14's
///     <see cref="Emote"/> or one of vg13's emote <see cref="Lines"/> (picked at random) where SS14 has no such emote.
///     Chat is the server's.
/// </summary>
public sealed partial class VgEmote : VgReagentEffect
{
    [DataField]
    public string? Emote;

    [DataField]
    public List<LocId> Lines = new();

    /// <summary>vg13 <c>M.stat == CONSCIOUS</c>: not while out cold, asleep or dead.</summary>
    [DataField]
    public bool Conscious;

    public override void Apply(VgReagentArgs args)
    {
        if (Conscious && !VgHyperzineOverdose.IsConscious(args))
            return;

        var line = Lines.Count > 0 ? Loc.GetString(IoCManager.Resolve<IRobustRandom>().Pick(Lines)) : null;
        var ev = new VgEmoteEvent(Emote, line);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

[ByRefEvent]
public readonly record struct VgEmoteEvent(string? Emote, string? Line = null);

/// <summary>
///     vg13 <c>to_chat(M, message)</c> from a reagent: a message only the mob sees.
/// </summary>
public sealed partial class VgMessage : VgReagentEffect
{
    [DataField]
    public LocId? Message;

    /// <summary>
    ///     vg13 <c>to_chat(M, pick(...))</c>: one of these, at random, in place of <see cref="Message"/>.
    /// </summary>
    [DataField]
    public List<LocId> Messages = new();

    [DataField]
    public bool Warning;

    /// <summary>
    ///     vg13 <c>visible_message(others, self)</c>: what everyone else sees, given the drinker as "target".
    /// </summary>
    [DataField]
    public LocId? Others;

    public override void Apply(VgReagentArgs args)
    {
        var message = Messages.Count > 0 ? IoCManager.Resolve<IRobustRandom>().Pick(Messages) : Message;
        if (message == null)
            return;

        var others = Others == null ? null : Loc.GetString(Others.Value, ("target", args.Target));
        args.System<VgPopupSystem>().Visible(args.Target, others, Loc.GetString(message.Value), null,
            Warning ? PopupType.MediumCaution : PopupType.Medium);
    }
}

/// <summary>
///     vg13 citalopram and paroxetine: a calming message on the first tick and every 300 seconds after, with a
///     <see cref="BreakChance"/> percent chance of the mind breaking instead (hallucination), and a warning once when
///     the last 0.1 units are left.
/// </summary>
public sealed partial class VgMindStabilizer : VgReagentEffect
{
    /// <summary>
    ///     vg13 <c>world.time &gt; data + 3000</c>: 300 seconds of 2-second Life() ticks.
    /// </summary>
    private const int Every = 150;

    [DataField(required: true)]
    public LocId Stable;

    [DataField(required: true)]
    public LocId Fading;

    [DataField]
    public LocId? Broken;

    [DataField]
    public float BreakChance;

    [DataField]
    public float Hallucination = 200;

    public override void Apply(VgReagentArgs args)
    {
        var popup = args.System<VgPopupSystem>();
        var volume = args.Volume.Float();
        if (volume <= 0.105f)
        {
            // Metabolised 0.01 at a time, so the warning comes when exactly 0.1 is left.
            if (volume > 0.095f)
                popup.Self(args.Target, Loc.GetString(Fading), null, PopupType.MediumCaution);
            return;
        }

        if (args.Tick % Every != 0)
            return;

        if (Broken != null && BreakChance > 0 && IoCManager.Resolve<IRobustRandom>().Prob(BreakChance / 100))
        {
            popup.Self(args.Target, Loc.GetString(Broken.Value), null, PopupType.MediumCaution);
            args.System<VgStatusSystem>().AddHallucination(args.Target, Hallucination);
            return;
        }

        popup.Self(args.Target, Loc.GetString(Stable), null, PopupType.Medium);
    }
}

/// <summary>
///     vg13 dietine: <c>calorie_burn_rate += calorie_burn_rate * 3</c> while it's in the body, as extra calories burned
///     each Life() tick.
/// </summary>
public sealed partial class VgBurnCalories : VgReagentEffect
{
    [DataField]
    public float Multiplier = 3;

    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgNutritionComponent? nutrition))
            return;

        args.System<VgNutritionSystem>().AddNutrition(args.Target, -nutrition.CalorieBurnRate * Multiplier, nutrition);
    }
}

/// <summary>
///     Several effects behind one <c>if(prob(x))</c> or tick range: they all happen together or not at all.
/// </summary>
/// <summary>
///     vg13 <c>if(prob(a)) ... else if(prob(b)) ... else ...</c>: the first of <see cref="Effects"/> whose own
///     <c>chance</c> rolls true is applied, and none after it.
/// </summary>
public sealed partial class VgFirstOf : VgReagentEffect
{
    [DataField]
    public List<VgReagentEffect> Effects = new();

    public override void Apply(VgReagentArgs args)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        foreach (var effect in Effects)
        {
            if (effect.Chance < 100 && !random.Prob(effect.Chance / 100))
                continue;

            effect.Apply(args);
            return;
        }
    }
}

public sealed partial class VgGroup : VgReagentEffect
{
    [DataField]
    public List<VgReagentEffect> Effects = new();

    public override void Apply(VgReagentArgs args)
    {
        foreach (var effect in Effects)
        {
            effect.Apply(args);
        }
    }
}

/// <summary>
///     vg13 alpha-amanitin: sits in the body, then ravages the liver. Active once at most 3 units are left after a
///     minute (both only move one way, so it stays active); the switch on the tick runs regardless. vg13's speed-up of
///     the tick once the liver is gone isn't copied.
/// </summary>
public sealed partial class VgAmanitin : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        var popup = args.System<VgPopupSystem>();
        var tick = args.Tick;
        var activated = args.Volume.Float() <= 3 && tick >= 60;
        args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body);
        var bodySystem = args.System<SharedVgBodySystem>();
        VgOrgan? liver = null;
        if (body != null && bodySystem.TryGetOrgan((args.Target, body), VgOrgans.Liver, out var found))
            liver = found;
        var liverWorks = liver != null && liver.Damage < liver.MinBrokenDamage;

        if (activated && body != null)
        {
            if (random.Prob(0.08f))
                popup.Self(args.Target, Loc.GetString("vg-reagent-amanitin-ill"), null, PopupType.MediumCaution);
            if (random.Prob(Math.Min(tick / 10f, 100) / 100))
                new VgVomit().Apply(args);

            if (liverWorks)
            {
                bodySystem.AdjustOrganDamage((args.Target, body), liver!, tick * 0.01f);
                new VgAdjustDamage { Type = "Toxin", Amount = MathF.Round(tick / 20f), Flat = true }.Apply(args);
            }
            else
            {
                new VgAdjustDamage { Type = "Toxin", Amount = MathF.Round(tick / 10f), Flat = true }.Apply(args);
            }
        }

        if (tick is >= 1 and <= 30)
        {
            args.System<VgStatusSystem>().Druggy(args.Target, 10);
        }
        else if (tick is >= 540 and <= 600 && body != null)
        {
            if (random.Prob(0.12f))
                popup.Self(args.Target, Loc.GetString("vg-reagent-amanitin-ill"), null, PopupType.MediumCaution);
            new VgAdjustDamage { Type = "Toxin", Amount = 0.1f, Flat = true }.Apply(args);
            if (random.Prob(0.08f))
                new VgVomit().Apply(args);
        }
        else if (tick >= 601 && body != null)
        {
            if (random.Prob(0.2f))
                popup.Self(args.Target, Loc.GetString("vg-reagent-amanitin-deathly"), null, PopupType.LargeCaution);
            if (liverWorks)
                bodySystem.AdjustOrganDamage((args.Target, body), liver!, 10);
            else
                new VgAdjustDamage { Type = "Toxin", Amount = 60, Flat = true }.Apply(args);
        }
    }
}

/// <summary>
///     vg13 hemoscyanine: <c>H.vessel.remove_reagent(BLOOD, x)</c>, in vg13 blood units (a full human has 560), scaled
///     onto the SS14 bloodstream. Nothing for bloodless species.
/// </summary>
public sealed partial class VgDrainBlood : VgReagentEffect
{
    private const float VgBloodVolumeMax = 560f;

    [DataField(required: true)]
    public float Amount;

    public override void Apply(VgReagentArgs args)
    {
        if (!args.EntityManager.TryGetComponent(args.Target, out VgBodyComponent? body) || !body.HasBlood
            || !args.EntityManager.TryGetComponent(args.Target, out BloodstreamComponent? bloodstream))
        {
            return;
        }

        var reference = bloodstream.BloodReferenceSolution;
        var max = reference.Volume.Float() * bloodstream.MaxVolumeModifier;
        args.System<BloodstreamSystem>()
            .TryModifyBloodLevel((args.Target, bloodstream), FixedPoint2.New(-Amount * max / VgBloodVolumeMax));
    }
}
