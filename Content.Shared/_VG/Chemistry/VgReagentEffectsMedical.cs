using Content.Shared._VG.Body;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Damage.Systems;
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
///     vg13 <c>M.say("*cough")</c> and the like: the mob does an emote. Chat is the server's.
/// </summary>
public sealed partial class VgEmote : VgReagentEffect
{
    [DataField(required: true)]
    public string Emote = string.Empty;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgEmoteEvent(Emote);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

[ByRefEvent]
public readonly record struct VgEmoteEvent(string Emote);

/// <summary>
///     vg13 <c>to_chat(M, message)</c> from a reagent: a message only the mob sees.
/// </summary>
public sealed partial class VgMessage : VgReagentEffect
{
    [DataField(required: true)]
    public LocId Message;

    [DataField]
    public bool Warning;

    public override void Apply(VgReagentArgs args)
    {
        args.System<VgPopupSystem>().Self(args.Target, Loc.GetString(Message), null,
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
