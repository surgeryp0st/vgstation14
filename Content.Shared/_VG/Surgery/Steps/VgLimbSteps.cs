using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Species;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/robolimbs.dm and headreattach.dm: getting a stump ready and putting a limb or head
// back on. Not ported yet: robotic limbs (/obj/item/robot_parts). Steps of a stump don't make the patient squirm, as
// in vg13.

/// <summary>
///     vg13 /datum/surgery_step/limb and /datum/surgery_step/head: the limb is gone and the one it hangs off isn't.
/// </summary>
public abstract partial class VgStumpStep : VgSurgeryStep
{
    /// <summary>
    ///     vg13 /datum/surgery_step/head: the head, aimed at exactly. Otherwise any other limb.
    /// </summary>
    [DataField]
    public bool Head;

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Limb is not { } limb || (limb.Status & VgLimbStatus.Destroyed) == 0)
            return VgSurgeryUse.No;

        if (Body(args).GetParent(args.Target.Comp, limb) is { } parent && (parent.Status & VgLimbStatus.Destroyed) != 0)
            return VgSurgeryUse.No;

        if (Head ? args.Zone != VgLimbs.Head : limb.Id == VgLimbs.Head)
            return VgSurgeryUse.No;

        return VgSurgeryUse.Yes;
    }

    protected static SharedVgBodySystem Body(VgSurgeryArgs args) => args.System<SharedVgBodySystem>();

    /// <summary>
    ///     vg13 fail_step()s hurt the limb the stump is on.
    /// </summary>
    protected static VgLimb? Parent(VgSurgeryArgs args) => Body(args).GetParent(args.Target.Comp, args.Affected);

    protected static void Visible(VgSurgeryArgs args, string key, VgLimb? limb = null)
    {
        var msg = args.Surgery.MessageArgs(args);
        if (limb != null)
            msg = msg.Where(a => a.Item1 != "limb").Append(("limb", Loc.GetString(limb.Name))).ToArray();

        args.Surgery.Visible(args, Loc.GetString(key + "-others", msg), Loc.GetString(key + "-self", msg));
    }

    /// <summary>
    ///     vg13 isslimeperson(): slime people only take back what's theirs.
    /// </summary>
    protected static bool IsSlime(VgSurgeryArgs args)
    {
        return args.System<VgSpeciesSystem>().Get(args.Target)?.ID == SlimeSpecies;
    }

    protected const string SlimeSpecies = "Slime";

    protected static void NotSure(VgSurgeryArgs args)
    {
        args.Surgery.Self(args, Loc.GetString("vg-surgery-stump-not-sure", args.Surgery.MessageArgs(args)));
    }
}

/// <summary>
///     vg13 limb/cut: cutting away flesh where the limb was.
/// </summary>
public sealed partial class VgStumpCutStep : VgStumpStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-stump-cut-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-stump-cut-end");
        args.Affected.Status |= VgLimbStatus.CutAway;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, "vg-surgery-stump-cut-fail", parent);
        Body(args).AddWound(args.Target, parent, VgWoundType.Cut, 10);
    }
}

/// <summary>
///     vg13 limb/mend: repositioning flesh and nerve endings.
/// </summary>
public sealed partial class VgStumpMendStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) != VgSurgeryUse.No && (args.Affected.Status & VgLimbStatus.CutAway) != 0
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-stump-mend-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-stump-mend-end");
        args.Affected.Open = 3;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, "vg-surgery-stump-mend-fail", parent);
        Body(args).ApplyDamage(args.Target, parent.Id, 10, 0);
    }
}

/// <summary>
///     vg13 limb/prepare and head/prepare: searing the stump ready for a limb.
/// </summary>
public sealed partial class VgStumpPrepareStep : VgStumpStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsHot(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        var ready = Head ? args.Affected.Stage == 3 : args.Affected.Open == 3;
        return ready ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, Head ? "vg-surgery-head-prepare-begin" : "vg-surgery-stump-prepare-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, Head ? "vg-surgery-head-prepare-end" : "vg-surgery-stump-prepare-end");
        Body(args).MakeAttachable(args.Target, args.Affected);
        if (Head)
            args.Affected.Stage = 4;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, Head ? "vg-surgery-head-prepare-fail" : "vg-surgery-stump-prepare-fail", parent);
        Body(args).ApplyDamage(args.Target, parent.Id, 0, 10);
    }
}

/// <summary>
///     vg13 limb/attach_flesh and head/attach: putting the severed limb back where it goes.
/// </summary>
public sealed partial class VgAttachLimbStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No ||
            !args.EntityManager.TryGetComponent<VgLimbItemComponent>(args.Tool, out var item))
        {
            return VgSurgeryUse.No;
        }

        var limb = args.Affected;
        if ((limb.Status & VgLimbStatus.Attachable) == 0 || item.Limb != limb.Id || Head && limb.Stage != 4)
            return VgSurgeryUse.No;

        if (!Head && IsSlime(args) && item.Species != SlimeSpecies)
        {
            NotSure(args);
            return VgSurgeryUse.No;
        }

        return VgSurgeryUse.Yes;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, Head ? "vg-surgery-head-attach-begin" : "vg-surgery-stump-attach-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, Head ? "vg-surgery-head-attach-end" : "vg-surgery-stump-attach-end");
        if (args.EntityManager.TryGetComponent<VgLimbItemComponent>(args.Tool, out var item))
            Body(args).AttachLimb(args.Target, args.Affected, (args.Tool, item));
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, Head ? "vg-surgery-head-attach-fail" : "vg-surgery-stump-attach-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 10, 0);
    }
}

/// <summary>
///     vg13 limb/attach_plank: a peg limb where the limb was.
/// </summary>
public sealed partial class VgAttachPegStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        if (IsSlime(args))
        {
            NotSure(args);
            return VgSurgeryUse.No;
        }

        return (args.Affected.Status & VgLimbStatus.Attachable) != 0 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-stump-attach-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-stump-attach-end");
        Body(args).AttachPeg(args.Target, args.Affected, args.Tool);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-stump-attach-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 10, 0);
    }
}

/// <summary>
///     vg13 head/peel: peeling back the flesh where the head was.
/// </summary>
public sealed partial class VgHeadPeelStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) != VgSurgeryUse.No && args.Affected.Stage == 0 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-head-peel-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-head-peel-end");
        args.Affected.Status |= VgLimbStatus.CutAway;
        args.Affected.Stage = 1;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, "vg-surgery-head-peel-fail", parent);
        Body(args).AddWound(args.Target, parent, VgWoundType.Cut, 10);
    }
}

/// <summary>
///     vg13 head/shape: reshaping the neck.
/// </summary>
public sealed partial class VgHeadShapeStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) != VgSurgeryUse.No && (args.Affected.Status & VgLimbStatus.CutAway) != 0 &&
               args.Affected.Stage == 1
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-head-shape-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-head-shape-end");
        args.Affected.Stage = 2;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, "vg-surgery-head-shape-fail", parent);
        Body(args).ApplyDamage(args.Target, parent.Id, 10, 0);
    }
}

/// <summary>
///     vg13 head/suture: stapling the neck into place.
/// </summary>
public sealed partial class VgHeadSutureStep : VgStumpStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) != VgSurgeryUse.No && args.Affected.Stage == 2 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-head-suture-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-head-suture-end");
        args.Affected.Stage = 3;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        if (Parent(args) is not { } parent)
            return;

        Visible(args, "vg-surgery-head-suture-fail", parent);
        Body(args).ApplyDamage(args.Target, parent.Id, 10, 0);
    }
}
