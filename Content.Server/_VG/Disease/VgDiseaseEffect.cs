using Content.Shared._VG.Disease;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 /datum/disease2/effect: one symptom of a strain. Each subclass is one vg13 effect; its name and description
///     are the locale strings <c>vg-disease-effect-{Id}</c> and <c>vg-disease-effect-{Id}-desc</c>. The instance
///     carries the strain's rolls (<see cref="Chance"/>, <see cref="Multiplier"/>) and how often it has gone off.
/// </summary>
public abstract class VgDiseaseEffect
{
    /// <summary>
    ///     vg13's type name, e.g. "sneeze" for /datum/disease2/effect/sneeze.
    /// </summary>
    public abstract string Id { get; }

    /// <summary>
    ///     The disease stage this symptom belongs to; it shows from that stage on.
    /// </summary>
    public abstract int Stage { get; }

    public abstract VgEffectDanger Badness { get; }

    /// <summary>
    ///     vg13 initial(chance): the lowest roll of the per-activation percent chance.
    /// </summary>
    public virtual float BaseChance => 3;

    public virtual float MaxChance => 6;

    public virtual float MaxMultiplier => 1;

    /// <summary>
    ///     How many times it may go off; -1 for no limit.
    /// </summary>
    public virtual int MaxCount => -1;

    /// <summary>
    ///     vg13 restricted: never rolled at random, only set up on purpose.
    /// </summary>
    public virtual bool Restricted => false;

    public float Chance;
    public float Multiplier = 1;
    public int Count;

    /// <summary>
    ///     vg13 affect_voice_active: <see cref="AffectVoice"/> runs on everything the host says.
    /// </summary>
    public bool VoiceActive;

    /// <summary>
    ///     vg13 affect_mob_voice().
    /// </summary>
    public virtual string AffectVoice(string message) => message;

    /// <summary>
    ///     vg13 on_touch(): the host bumped, was bumped, or was touched by hand.
    /// </summary>
    public virtual void OnTouch(VgEffectArgs args, EntityUid toucher, EntityUid touched, bool bump)
    {
    }

    protected VgDiseaseEffect()
    {
        Chance = BaseChance;
    }

    /// <summary>
    ///     The guts of the effect: rolled at <see cref="Chance"/> percent every activation.
    /// </summary>
    public virtual void Activate(VgEffectArgs args)
    {
    }

    /// <summary>
    ///     Undoes whatever lasting changes <see cref="Activate"/> made, when the disease leaves. Only called if it went
    ///     off at least once.
    /// </summary>
    public virtual void Deactivate(VgEffectArgs args)
    {
    }

    /// <summary>
    ///     Every activation of the disease while alive, once the effect has gone off at least once.
    /// </summary>
    public virtual void SideEffect(VgEffectArgs args)
    {
    }

    /// <summary>
    ///     When the host dies.
    /// </summary>
    public virtual void OnDeath(VgEffectArgs args)
    {
    }

    /// <summary>
    ///     vg13 can_run_effect().
    /// </summary>
    public bool CanRun(IRobustRandom random, int activeStage)
    {
        return (Count < MaxCount || MaxCount == -1) && (Stage <= activeStage || activeStage == -1) &&
               random.Prob(Math.Clamp(Chance / 100f, 0, 1));
    }

    /// <summary>
    ///     vg13 minormutate(): a 20% chance to reroll the chance between its lowest and highest.
    /// </summary>
    public void MinorMutate(IRobustRandom random)
    {
        if (random.Prob(0.2f))
            Chance = random.Next((int) BaseChance, (int) MaxChance + 1);
    }

    /// <summary>
    ///     vg13 multiplier_tweak().
    /// </summary>
    public void TweakMultiplier(float tweak)
    {
        Multiplier = Math.Clamp(Multiplier + tweak, 1, Math.Max(1, MaxMultiplier));
    }

    /// <summary>
    ///     vg13 getcopy(): the rolls carry over, the activation count doesn't.
    /// </summary>
    public VgDiseaseEffect Copy()
    {
        var copy = (VgDiseaseEffect) MemberwiseClone();
        copy.Count = 0;
        copy.VoiceActive = false;
        copy.ResetCopy();
        return copy;
    }

    /// <summary>
    ///     Clears per-host state a subclass keeps, on a copy.
    /// </summary>
    protected virtual void ResetCopy()
    {
    }
}

/// <summary>
///     What an effect acts on: the host, the strain, and the disease system's helpers.
/// </summary>
public readonly record struct VgEffectArgs(EntityUid Mob, VgDisease Disease, VgDiseaseEffect Effect, VgDiseaseSystem System)
{
    public float Multiplier => Effect.Multiplier;

    public IEntityManager EntMan => System.Entities;
}
