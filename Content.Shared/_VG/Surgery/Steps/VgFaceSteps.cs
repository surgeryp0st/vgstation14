using Content.Shared._VG.Body;
using Content.Shared._VG.Status;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/face.dm: facial reconstruction, which puts a disfigured face back together.

/// <summary>
///     vg13 /datum/surgery_step/face: on the mouth, at the given <see cref="VgBodyComponent.FaceStage"/>.
/// </summary>
public abstract partial class VgFaceStep : VgGenericStep
{
    protected static bool OnMouth(VgSurgeryArgs args)
    {
        return args.Zone == VgLimbs.Mouth && args.Limb is { } limb && (limb.Status & VgLimbStatus.Destroyed) == 0;
    }

    protected static void SetStage(VgSurgeryArgs args, int stage)
    {
        args.Target.Comp.FaceStage = stage;
        args.EntityManager.Dirty(args.Target);
    }
}

/// <summary>
///     vg13 generic/cut_face: cutting open the face and neck. Only on a patient who's under (or toughing it out).
/// </summary>
public sealed partial class VgCutFaceStep : VgFaceStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (!OnMouth(args) || args.Target.Comp.FaceStage != 0)
            return VgSurgeryUse.No;

        var use = base.CanUse(args);
        return use == VgSurgeryUse.Yes && args.Surgery.Anesthetised(args) ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-face-cut-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-cut-end");
        SetStage(args, 1);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-cut-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 60);
        args.System<VgStatusSystem>().AddLoseBreath(args.Target, 10);
    }
}

/// <summary>
///     vg13 face/mend_vocal.
/// </summary>
public sealed partial class VgMendVocalStep : VgFaceStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OnMouth(args) && args.Target.Comp.FaceStage == 1 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-face-vocal-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-vocal-end");
        SetStage(args, 2);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-vocal-fail");
        args.System<VgStatusSystem>().AddLoseBreath(args.Target, 10);
    }
}

/// <summary>
///     vg13 face/fix_face: pulling the skin back in place.
/// </summary>
public sealed partial class VgFixFaceStep : VgFaceStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OnMouth(args) && args.Target.Comp.FaceStage == 2 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-face-fix-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-fix-end");
        SetStage(args, 3);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-fix-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 10, 0);
    }
}

/// <summary>
///     vg13 face/cauterize: closing up; after the skin's back in place, the face is repaired.
/// </summary>
public sealed partial class VgCauterizeFaceStep : VgFaceStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsHot(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OnMouth(args) && args.Target.Comp.FaceStage > 0 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args) => Visible(args, "vg-surgery-face-cauterize-begin");

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-cauterize-end");
        var limb = args.Affected;
        limb.Open = 0;
        limb.Status &= ~VgLimbStatus.Bleeding;

        var repaired = args.Target.Comp.FaceStage == 3;
        SetStage(args, 0);
        if (repaired)
        {
            Body(args).RepairFace(args.Target);
            var repairedText = Loc.GetString("vg-surgery-face-repaired", args.Surgery.MessageArgs(args));
            args.Surgery.Visible(args, repairedText, repairedText);
        }
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-face-cauterize-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 0, 4);
    }
}
