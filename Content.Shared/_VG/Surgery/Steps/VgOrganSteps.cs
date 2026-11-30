using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Damage;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/organs_internal.dm: treating, detaching, removing, transplanting and reattaching
// internal organs. Not ported: the alien embryo (no aliens yet) and cutting into a lobe of the brain (vg13's
// specific brain damages aren't in).

/// <summary>
///     vg13 /datum/surgery_step/internal: the limb is open all the way (past the ribcage or skull, if it has one).
/// </summary>
public abstract partial class VgInternalStep : VgSurgeryStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return args.Limb is { } limb && limb.Open == (limb.Encased != null ? 3 : 2) ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    /// <summary>
    ///     vg13 affected.internal_organs.
    /// </summary>
    protected static IEnumerable<VgOrgan> OrgansIn(VgSurgeryArgs args)
    {
        var limb = args.Affected.Id;
        return args.Target.Comp.Organs.Values.Where(o => o.Parent == limb);
    }

    protected static (string, object)[] Msg(VgSurgeryArgs args)
    {
        var msg = new List<(string, object)>(args.Surgery.MessageArgs(args));
        if (args.ChosenOrgan is { } organ)
            msg.Add(("organ", Loc.GetString(organ.Name)));
        return msg.ToArray();
    }

    protected static void Visible(VgSurgeryArgs args, string key)
    {
        args.Surgery.Visible(args, Loc.GetString(key + "-others", Msg(args)), Loc.GetString(key + "-self", Msg(args)));
    }

    protected static void Pain(VgSurgeryArgs args, string key)
    {
        args.Surgery.Pain(args, Loc.GetString(key, Msg(args)));
    }

    protected static SharedVgBodySystem Body(VgSurgeryArgs args) => args.System<SharedVgBodySystem>();

    protected static void Toxin(VgSurgeryArgs args, float amount)
    {
        var proto = IoCManager.Resolve<IPrototypeManager>();
        args.System<DamageableSystem>().TryChangeDamage(args.Target.Owner,
            new DamageSpecifier(proto.Index<DamageTypePrototype>(VgDamageTranslation.Toxin), amount), true);
    }
}

/// <summary>
///     vg13 fix_organ: bandaging up the damaged organs inside (organic ones; robotic ones take <see cref="VgFixRoboticOrganStep"/>).
/// </summary>
public sealed partial class VgFixOrganStep : VgInternalStep
{
    /// <summary>
    ///     vg13 fail_step(): toxin from a slipped regenerative membrane (advanced kit) or gauze.
    /// </summary>
    [DataField]
    public float FailToxin = 5;

    /// <summary>
    ///     Organ damage, and a cut, from a slipped roll of gauze.
    /// </summary>
    [DataField]
    public float FailOrganDamage = 2;

    [DataField]
    public float FailCut;

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        // vg13 only looks at the first damaged organ: if it's robotic, this isn't the step.
        var damaged = OrgansIn(args).FirstOrDefault(o => o.Damage > 0);
        return damaged != null && damaged.Robotic < 2 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        foreach (var organ in OrgansIn(args).Where(o => o.Damage > 0 && o.Robotic < 2))
        {
            args.Surgery.Visible(args,
                Loc.GetString("vg-surgery-fix-organ-begin-others", Msg(args).Append(("organ", Loc.GetString(organ.Name))).ToArray()),
                Loc.GetString("vg-surgery-fix-organ-begin-self", Msg(args).Append(("organ", Loc.GetString(organ.Name))).ToArray()));
        }

        Pain(args, "vg-surgery-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        foreach (var organ in OrgansIn(args).ToList())
        {
            if (organ.Damage <= 0 || organ.Robotic >= 2)
                continue;

            args.Surgery.Visible(args,
                Loc.GetString("vg-surgery-fix-organ-end-others", Msg(args).Append(("organ", Loc.GetString(organ.Name))).ToArray()),
                Loc.GetString("vg-surgery-fix-organ-end-self", Msg(args).Append(("organ", Loc.GetString(organ.Name))).ToArray()));
            Body(args).HealOrganDamage(args.Target, organ, organ.Damage);
        }
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-organ-fail");
        Toxin(args, FailToxin);
        if (FailCut > 0)
            Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, FailCut);

        foreach (var organ in OrgansIn(args).Where(o => o.Damage > 0).ToList())
        {
            Body(args).TakeOrganDamage(args.Target, organ, FailOrganDamage, silent: true);
        }
    }
}

/// <summary>
///     vg13 fix_organ_robotic: repairing damaged robotic organs.
/// </summary>
public sealed partial class VgFixRoboticOrganStep : VgInternalStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        var damaged = OrgansIn(args).FirstOrDefault(o => o.Damage > 0);
        return damaged != null && damaged.Robotic >= 2 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-robotic-begin");
        Pain(args, "vg-surgery-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-robotic-end");
        foreach (var organ in OrgansIn(args).Where(o => o.Damage > 0 && o.Robotic >= 2).ToList())
        {
            Body(args).HealOrganDamage(args.Target, organ, organ.Damage);
        }
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-robotic-fail");
        Toxin(args, 5);
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 5);
        foreach (var organ in OrgansIn(args).ToList())
        {
            Body(args).TakeOrganDamage(args.Target, organ, args.Random.Next(3, 6), silent: true);
        }
    }
}

/// <summary>
///     vg13 detatch_organ: cutting an organ loose, ready to take out.
/// </summary>
public sealed partial class VgDetachOrganStep : VgInternalStep
{
    public override bool ChoosesOrgan => true;

    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override IEnumerable<VgOrgan> OrganChoices(VgSurgeryArgs args)
    {
        return args.Limb == null ? Array.Empty<VgOrgan>() : OrgansIn(args).Where(o => !o.CutAway);
    }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        return args.Organ == null || args.ChosenOrgan is { CutAway: false } ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-detach-organ-begin");
        Pain(args, "vg-surgery-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-detach-organ-end");
        if (args.ChosenOrgan is { } organ)
            Body(args).CutAwayOrgan(args.Target, organ);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-detach-organ-fail");
        // vg13 createwound(CUT, rand(30, 50), 1): an artery, so it bleeds inside too.
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, args.Random.Next(30, 51));
        Body(args).AddInternalBleeding(args.Target, args.Affected);
    }
}

/// <summary>
///     vg13 remove_organ: taking out an organ that's been cut loose.
/// </summary>
public sealed partial class VgRemoveOrganStep : VgInternalStep
{
    public override bool ChoosesOrgan => true;

    public override IEnumerable<VgOrgan> OrganChoices(VgSurgeryArgs args)
    {
        return args.Limb == null ? Array.Empty<VgOrgan>() : OrgansIn(args).Where(o => o.CutAway);
    }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        return args.Organ == null || args.ChosenOrgan is { CutAway: true } ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-remove-organ-begin");
        Pain(args, "vg-surgery-remove-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-remove-organ-end");
        if (args.ChosenOrgan is { } organ)
            Body(args).RemoveOrgan(args.Target, organ, args.User);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-remove-organ-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Bruise, 20);
    }
}

/// <summary>
///     vg13 replace_organ: putting an organ item in, where that organ goes and is missing.
/// </summary>
public sealed partial class VgReplaceOrganStep : VgInternalStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (!args.EntityManager.TryGetComponent<VgOrganItemComponent>(args.Tool, out var item) || args.Limb == null)
            return VgSurgeryUse.No;

        if (Body(args).CantInsert(args.Target, (args.Tool, item), args.Affected) is { } why)
        {
            args.Surgery.Self(args, why);
            return VgSurgeryUse.No;
        }

        return base.CanUse(args);
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-replace-organ-begin");
        Pain(args, "vg-surgery-replace-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-replace-organ-end");
        if (!args.EntityManager.TryGetComponent<VgOrganItemComponent>(args.Tool, out var item))
            return;

        args.System<SharedHandsSystem>().TryDrop(args.User, args.Tool, checkActionBlocker: false);
        Body(args).InsertOrgan(args.Target, (args.Tool, item));
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-replace-organ-fail");
        if (args.EntityManager.TryGetComponent<VgOrganItemComponent>(args.Tool, out var item) && item.Data != null)
        {
            item.Data.Damage += args.Random.Next(3, 6);
            args.EntityManager.Dirty(args.Tool, item);
        }
    }
}

/// <summary>
///     vg13 attach_organ: reconnecting an organ that's been cut loose.
/// </summary>
public sealed partial class VgAttachOrganStep : VgInternalStep
{
    public override bool ChoosesOrgan => true;

    public override IEnumerable<VgOrgan> OrganChoices(VgSurgeryArgs args)
    {
        return args.Limb == null ? Array.Empty<VgOrgan>() : OrgansIn(args).Where(o => o.CutAway);
    }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        return args.Organ == null || args.ChosenOrgan is { CutAway: true } ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-attach-organ-begin");
        Pain(args, "vg-surgery-attach-organ-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-attach-organ-end");
        if (args.ChosenOrgan is { } organ)
            Body(args).AttachOrgan(args.Target, organ);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-attach-organ-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Bruise, 20);
    }
}
