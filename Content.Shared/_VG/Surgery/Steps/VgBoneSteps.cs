using Content.Shared._VG.Body;
using Content.Shared._VG.CCVar;
using Robust.Shared.Configuration;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/bones.dm: fracture repair. Glue the bone, set it (or mend the skull), glue it again.

/// <summary>
///     Bone steps work on a limb that's open to the bone, or on a body with no skin at all.
/// </summary>
public abstract partial class VgBoneStep : VgSurgeryStep
{
    protected static bool OpenToBone(VgSurgeryArgs args)
    {
        return args.Limb is { } limb &&
               (limb.Open >= 2 || args.System<Content.Shared._VG.Species.VgSpeciesSystem>().Get(args.Target)?.NoSkin == true);
    }

    protected static void Visible(VgSurgeryArgs args, string key)
    {
        var msg = args.Surgery.MessageArgs(args);
        args.Surgery.Visible(args, Loc.GetString(key + "-others", msg), Loc.GetString(key + "-self", msg));
    }

    protected static void Pain(VgSurgeryArgs args, string key)
    {
        args.Surgery.Pain(args, Loc.GetString(key, args.Surgery.MessageArgs(args)));
    }

    protected static SharedVgBodySystem Body(VgSurgeryArgs args) => args.System<SharedVgBodySystem>();

    /// <summary>
    ///     vg13 finish_bone/bone_mender end_step(): the fracture is gone, and the limb's brute damage drops to just under
    ///     the breaking point so it doesn't snap again at once.
    /// </summary>
    protected static void Mend(VgSurgeryArgs args)
    {
        var limb = args.Affected;
        limb.Status &= ~(VgLimbStatus.Broken | VgLimbStatus.Splinted);
        limb.Stage = 0;
        limb.PermaInjury = 0;

        var multiplier = IoCManager.Resolve<IConfigurationManager>().GetCVar(VgCCVars.OrganHealthMultiplier);
        if (limb.BruteDamage >= limb.MinBrokenDamage * multiplier)
        {
            var heal = limb.BruteDamage - (limb.MinBrokenDamage - args.Random.Next(3, 6)) * multiplier;
            Body(args).HealLimbDamage(args.Target, limb, heal, 0);
        }
    }
}

/// <summary>
///     vg13 glue_bone.
/// </summary>
public sealed partial class VgGlueBoneStep : VgBoneStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OpenToBone(args) && args.Affected.Stage == 0 && (args.Affected.Status & VgLimbStatus.Broken) != 0
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-glue-bone-begin");
        Pain(args, "vg-surgery-glue-bone-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-glue-bone-end");
        args.Affected.Stage = 1;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-glue-bone-fail");
    }
}

/// <summary>
///     vg13 set_bone: setting a bone that isn't broken breaks it.
/// </summary>
public sealed partial class VgSetBoneStep : VgBoneStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OpenToBone(args) && args.Affected.Id != VgLimbs.Head && args.Affected.Stage == 1
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-set-bone-begin");
        Pain(args, "vg-surgery-set-bone-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        if ((args.Affected.Status & VgLimbStatus.Broken) != 0)
        {
            Visible(args, "vg-surgery-set-bone-end");
            args.Affected.Stage = 2;
        }
        else
        {
            Visible(args, "vg-surgery-set-bone-wrong");
            Body(args).Fracture(args.Target, args.Affected);
        }
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-set-bone-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Bruise, 5);
    }
}

/// <summary>
///     vg13 mend_skull.
/// </summary>
public sealed partial class VgMendSkullStep : VgBoneStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OpenToBone(args) && args.Affected.Id == VgLimbs.Head && args.Affected.Stage == 1
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-mend-skull-begin");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-mend-skull-end");
        args.Affected.Stage = 2;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        // vg13 also disfigures the face, which waits for the appearance port.
        Visible(args, "vg-surgery-mend-skull-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Bruise, 10);
    }
}

/// <summary>
///     vg13 finish_bone.
/// </summary>
public sealed partial class VgFinishBoneStep : VgBoneStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OpenToBone(args) && args.Affected.Stage == 2 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-finish-bone-begin");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-finish-bone-end");
        Mend(args);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-glue-bone-fail");
    }
}
