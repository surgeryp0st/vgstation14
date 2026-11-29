using Content.Shared._VG.Body;
using Content.Shared._VG.Species;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/generic.dm: opening a limb up, keeping it open, closing it and sawing it off.

/// <summary>
///     vg13 /datum/surgery_step/generic.
/// </summary>
public abstract partial class VgGenericStep : VgSurgeryStep
{
    /// <summary>
    ///     vg13 painful: the patient has to be under, or the step is harder.
    /// </summary>
    [DataField]
    public bool Painful = true;

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        // Eye surgery has its own steps.
        if (args.Zone == VgLimbs.Eyes || args.Limb is not { } limb)
            return VgSurgeryUse.No;

        if ((limb.Status & VgLimbStatus.Destroyed) != 0 || limb.IsPeg)
            return VgSurgeryUse.No;

        if (Painful && !args.Surgery.Anesthetised(args))
            return VgSurgeryUse.Squirming;

        return VgSurgeryUse.Yes;
    }

    protected static VgSpeciesPrototype? Species(VgSurgeryArgs args)
    {
        return args.System<VgSpeciesSystem>().Get(args.Target);
    }

    /// <summary>
    ///     vg13 NO_SKIN species can't be cut open; the surgeon is told.
    /// </summary>
    protected static bool HasSkin(VgSurgeryArgs args)
    {
        if (Species(args)?.NoSkin != true)
            return true;

        args.Surgery.Self(args, Loc.GetString("vg-surgery-no-skin", args.Surgery.MessageArgs(args)));
        return false;
    }

    protected static string Msg(VgSurgeryArgs args, string key)
    {
        return Loc.GetString(key, args.Surgery.MessageArgs(args));
    }

    /// <summary>
    ///     vg13 visible_message() with the <c>key</c>-others and <c>key</c>-self strings.
    /// </summary>
    protected static void Visible(VgSurgeryArgs args, string key)
    {
        args.Surgery.Visible(args, Msg(args, key + "-others"), Msg(args, key + "-self"));
    }

    protected static SharedVgBodySystem Body(VgSurgeryArgs args) => args.System<SharedVgBodySystem>();
}

/// <summary>
///     vg13 cut_with_laser: a bloodless incision, cut and clamped in one go.
/// </summary>
public sealed partial class VgCutWithLaserStep : VgGenericStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No || !HasSkin(args))
            return VgSurgeryUse.No;

        return args.Affected.Open == 0 && args.Zone != VgLimbs.Mouth ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-laser-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-laser-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-laser-end");
        var limb = args.Affected;
        limb.Open = 1;
        limb.Status |= VgLimbStatus.Bleeding;
        Body(args).AddWound(args.Target, limb, VgWoundType.Cut, 1);
        Body(args).ClampWounds(args.Target, limb);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-laser-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 7.5f);
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Burn, 12.5f);
    }
}

/// <summary>
///     vg13 cut_open: the incision.
/// </summary>
public sealed partial class VgCutOpenStep : VgGenericStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsSharp(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        if (use == VgSurgeryUse.No || !HasSkin(args))
            return VgSurgeryUse.No;

        return args.Affected.Open == 0 && args.Zone != VgLimbs.Mouth ? use : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cut-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-cut-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cut-end");
        args.Affected.Open = 1;
        args.Affected.Status |= VgLimbStatus.Bleeding;
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 1);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cut-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 10);
    }
}

/// <summary>
///     vg13 clamp_bleeders.
/// </summary>
public sealed partial class VgClampBleedersStep : VgGenericStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        if (Species(args)?.NoBlood == true)
        {
            args.Surgery.Self(args, Msg(args, "vg-surgery-no-vessels"));
            return VgSurgeryUse.No;
        }

        var limb = args.Affected;
        return limb.Open > 0 && (limb.Status & VgLimbStatus.Bleeding) != 0 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-clamp-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-clamp-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-clamp-end");
        Body(args).ClampWounds(args.Target, args.Affected);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-clamp-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 10);
    }
}

/// <summary>
///     vg13 retract_skin: keeping the incision open (the ribcage, in the chest).
/// </summary>
public sealed partial class VgRetractSkinStep : VgGenericStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No || !HasSkin(args))
            return VgSurgeryUse.No;

        return args.Affected.Open == 1 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    private static string Key(VgSurgeryArgs args, string stage)
    {
        var where = args.Zone switch
        {
            VgLimbs.Chest => "-chest",
            VgLimbs.Groin => "-groin",
            _ => string.Empty,
        };

        return $"vg-surgery-retract{where}-{stage}";
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, Key(args, "begin"));
        args.Surgery.Pain(args, Msg(args, "vg-surgery-retract-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, Key(args, "end"));
        args.Affected.Open = 2;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, Key(args, "fail"));
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 12, 0, sharp: 1);
    }
}

/// <summary>
///     vg13 cauterize: closing the incision.
/// </summary>
public sealed partial class VgCauterizeStep : VgGenericStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsHot(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No || !HasSkin(args))
            return VgSurgeryUse.No;

        return args.Affected.Open > 0 && args.Zone != VgLimbs.Mouth ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cauterize-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-cauterize-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cauterize-end");
        var limb = args.Affected;
        limb.Open = 0;
        limb.GermLevel = 0;
        limb.Status &= ~VgLimbStatus.Bleeding;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cauterize-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 0, 3);
    }
}

/// <summary>
///     vg13 cut_limb: sawing an arm, leg, hand or foot off.
/// </summary>
public sealed partial class VgCutLimbStep : VgSurgeryStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Zone == VgLimbs.Eyes || args.Limb is not { } limb || (limb.Status & VgLimbStatus.Destroyed) != 0)
            return VgSurgeryUse.No;

        return args.Zone is VgLimbs.Chest or VgLimbs.Groin or VgLimbs.Head or VgLimbs.Mouth
            ? VgSurgeryUse.No
            : VgSurgeryUse.Yes;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        args.Surgery.Visible(args, Loc.GetString("vg-surgery-amputate-begin-others", args.Surgery.MessageArgs(args)),
            Loc.GetString("vg-surgery-amputate-begin-self", args.Surgery.MessageArgs(args)));
        args.Surgery.Pain(args, Loc.GetString("vg-surgery-amputate-pain", args.Surgery.MessageArgs(args)));
    }

    public override void End(VgSurgeryArgs args)
    {
        args.Surgery.Visible(args, Loc.GetString("vg-surgery-amputate-end-others", args.Surgery.MessageArgs(args)),
            Loc.GetString("vg-surgery-amputate-end-self", args.Surgery.MessageArgs(args)));
        args.Affected.Open = 0;
        args.System<SharedVgBodySystem>().DropLimb(args.Target, args.Affected, force: true);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        args.Surgery.Visible(args, Loc.GetString("vg-surgery-amputate-fail-others", args.Surgery.MessageArgs(args)),
            Loc.GetString("vg-surgery-amputate-fail-self", args.Surgery.MessageArgs(args)));
        var body = args.System<SharedVgBodySystem>();
        body.AddWound(args.Target, args.Affected, VgWoundType.Cut, 30);
        body.Fracture(args.Target, args.Affected);
    }
}
