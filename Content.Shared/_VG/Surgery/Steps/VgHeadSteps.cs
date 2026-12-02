using Content.Shared._VG.Body;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/eye.dm (mending eyes), brainrepair.dm (bone chips and hematoma) and suturing.dm
// (stitching wounds shut).

/// <summary>
///     vg13 /datum/surgery_step/eye: on the eyes, of someone who has eyes. Not painful, and never squirming.
/// </summary>
public abstract partial class VgEyeStep : VgGenericStep
{
    /// <summary>
    ///     The <see cref="VgBodyComponent.EyesStage"/> this step works on.
    /// </summary>
    protected abstract int Stage { get; }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Zone != VgLimbs.Eyes || args.Limb == null || !Body(args).TryGetOrgan(args.Target.AsNullable(), VgOrgans.Eyes, out _))
            return VgSurgeryUse.No;

        return args.Target.Comp.EyesStage == Stage ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    /// <summary>
    ///     vg13 eyes.take_damage(5, 0).
    /// </summary>
    protected static void HurtEyes(VgSurgeryArgs args)
    {
        if (Body(args).TryGetOrgan(args.Target.AsNullable(), VgOrgans.Eyes, out var eyes))
            Body(args).TakeOrganDamage(args.Target, eyes, 5);
    }

    protected static void SetStage(VgSurgeryArgs args, int stage)
    {
        args.Target.Comp.EyesStage = stage;
        args.EntityManager.Dirty(args.Target);
    }
}

/// <summary>
///     vg13 eye/cut_open: separating the corneas.
/// </summary>
public sealed partial class VgCutEyesStep : VgEyeStep
{
    protected override int Stage => 0;

    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-eyes-cut-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-cut-end");
        SetStage(args, 1);
        // vg13 blinded += 1.5.
        args.System<VgStatusSystem>().Blind(args.Target, 1.5f);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-cut-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 10);
        HurtEyes(args);
    }
}

/// <summary>
///     vg13 eye/lift_eyes.
/// </summary>
public sealed partial class VgLiftEyesStep : VgEyeStep
{
    protected override int Stage => 1;

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-eyes-lift-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-lift-end");
        SetStage(args, 2);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-lift-fail");
        Body(args).ApplyDamage(args.Target, args.Zone, 10, 0);
        HurtEyes(args);
    }
}

/// <summary>
///     vg13 eye/mend_eyes: the nerves and lenses.
/// </summary>
public sealed partial class VgMendEyesStep : VgEyeStep
{
    protected override int Stage => 2;

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-eyes-mend-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-mend-end");
        SetStage(args, 3);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-mend-fail");
        Body(args).ApplyDamage(args.Target, args.Zone, 10, 0);
        HurtEyes(args);
    }
}

/// <summary>
///     vg13 eye/cauterize: closing up, which cures nearsightedness and blindness and heals the eyes.
/// </summary>
public sealed partial class VgCauterizeEyesStep : VgEyeStep
{
    protected override int Stage => 3;

    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsHot(args.Tool);

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-eyes-cauterize-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-cauterize-end");
        var target = args.Target;
        var entMan = args.EntityManager;

        // vg13 disabilities &= ~NEARSIGHTED and sdisabilities &= ~BLIND.
        args.System<VgRadiationSystem>().CureNearsighted(target);

        if (entMan.TryGetComponent<BlindableComponent>(target, out var blindable))
        {
            var blinding = args.System<BlindableSystem>();
            blinding.SetMinDamage((target, blindable), 0);
            blinding.AdjustEyeDamage((target, blindable), -blindable.EyeDamage);
        }

        // vg13 eye_blind = 0, eye_blurry = 0.
        var status = args.System<VgStatusSystem>();
        status.Unblind(target);
        status.AdjustBlur(target, -status.GetBlur(target));

        // vg13 eyes.damage = 0.
        if (Body(args).TryGetOrgan(target.AsNullable(), VgOrgans.Eyes, out var eyes))
            Body(args).AdjustOrganDamage(target, eyes, -eyes.Damage);

        SetStage(args, 0);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-eyes-cauterize-fail");
        Body(args).ApplyDamage(args.Target, args.Zone, 0, 5);
        HurtEyes(args);
    }
}

/// <summary>
///     vg13 /datum/surgery_step/brain: on a head open past the skull, with a damaged brain inside.
/// </summary>
public abstract partial class VgBrainStep : VgGenericStep
{
    protected abstract bool Damaged(float damage);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Zone != VgLimbs.Head || args.Limb is not { } limb || (limb.Status & VgLimbStatus.CutAway) != 0 ||
            limb.Open != 3)
        {
            return VgSurgeryUse.No;
        }

        return Body(args).TryGetOrgan(args.Target.AsNullable(), VgOrgans.Brain, out var brain) && Damaged(brain.Damage)
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    protected static void SetBrainDamage(VgSurgeryArgs args, float damage)
    {
        if (Body(args).TryGetOrgan(args.Target.AsNullable(), VgOrgans.Brain, out var brain))
            Body(args).AdjustOrganDamage(args.Target, brain, damage - brain.Damage);
    }
}

/// <summary>
///     vg13 brain/bone_chips: a lightly damaged brain (20 or less) is healed outright.
/// </summary>
public sealed partial class VgBoneChipsStep : VgBrainStep
{
    protected override bool Damaged(float damage) => damage > 0 && damage <= 20;

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-bone-chips-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-bone-chips-end");
        SetBrainDamage(args, 0);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-bone-chips-fail");
        // vg13 apply_damage(30, BRUTE, LIMB_HEAD, 1, sharp=1): 1% blocked.
        Body(args).ApplyDamage(args.Target, VgLimbs.Head, 29.7f, 0, sharp: 1);
    }
}

/// <summary>
///     vg13 brain/hematoma: a badly damaged brain (over 20) is brought back to 20, for bone chips to finish.
/// </summary>
public sealed partial class VgHematomaStep : VgBrainStep
{
    protected override bool Damaged(float damage) => damage > 20;

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-hematoma-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-hematoma-end");
        SetBrainDamage(args, 20);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-hematoma-fail");
        Body(args).ApplyDamage(args.Target, VgLimbs.Head, 19.8f, 0, sharp: 1);
    }
}

/// <summary>
///     vg13 suture_wounds: stitching a closed, organic limb's heavy damage down, a little at a time.
/// </summary>
public sealed partial class VgSutureWoundsStep : VgGenericStep
{
    /// <summary>
    ///     vg13 SUTURABLE_DAMAGE: what's left of a limb's damage no suture can stitch.
    /// </summary>
    public const float Suturable = 0.75f;

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Limb is not { } limb ||
            !args.EntityManager.TryGetComponent<VgSutureComponent>(args.Tool, out var suture))
        {
            return VgSurgeryUse.No;
        }

        if (limb.Open > 0)
        {
            args.Surgery.Self(args, Msg(args, "vg-surgery-suture-open"));
            return VgSurgeryUse.No;
        }

        if (!limb.IsOrganic || limb.IsPeg)
        {
            args.Surgery.Self(args, Msg(args, "vg-surgery-suture-not-organic"));
            return VgSurgeryUse.No;
        }

        var threshold = limb.MinBrokenDamage * Suturable;
        if (suture.HealBrute > 0)
        {
            if (limb.BruteDamage > threshold)
                return VgSurgeryUse.Yes;
            args.Surgery.Self(args, Msg(args, "vg-surgery-suture-brute-minor"));
        }

        if (suture.HealBurn > 0)
        {
            if (limb.BurnDamage > threshold)
                return VgSurgeryUse.Yes;
            args.Surgery.Self(args, Msg(args, "vg-surgery-suture-burn-minor"));
        }

        return VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        // vg13: no message, so the chat isn't spammed.
        args.Surgery.Pain(args, Msg(args, "vg-surgery-suture-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        if (!args.EntityManager.TryGetComponent<VgSutureComponent>(args.Tool, out var suture))
            return;

        var limb = args.Affected;
        Body(args).HealLimb(args.Target, limb, suture.HealBrute, suture.HealBurn);

        var threshold = limb.MinBrokenDamage * Suturable;
        if (suture.HealBrute > 0)
            Visible(args, limb.BruteDamage > threshold ? "vg-surgery-suture-brute-some" : "vg-surgery-suture-brute-done");
        if (suture.HealBurn > 0)
            Visible(args, limb.BurnDamage > threshold ? "vg-surgery-suture-burn-some" : "vg-surgery-suture-burn-done");
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-suture-fail");
        // vg13 apply_effects(agony = 30).
        args.System<VgStatusSystem>().AdjustHalloss(args.Target, 30);
    }
}
