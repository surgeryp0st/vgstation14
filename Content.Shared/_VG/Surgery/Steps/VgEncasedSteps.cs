using Content.Shared._VG.Body;
using Content.Shared._VG.Random;
using Content.Shared._VG.Species;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/encased.dm: sawing the ribcage or skull open, prying it apart, and back.
// vg13's open stages: 2 retracted skin, 2.5 bone sawn, 3 bone forced open.

/// <summary>
///     vg13 open_encased.
/// </summary>
public abstract partial class VgEncasedStep : VgSurgeryStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return args.Limb is { Encased: not null } limb &&
               (limb.Open >= 2 || args.System<VgSpeciesSystem>().Get(args.Target)?.NoSkin == true)
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    protected static (string, object)[] Msg(VgSurgeryArgs args)
    {
        var msg = new List<(string, object)>(args.Surgery.MessageArgs(args))
        {
            ("encased", args.Affected.Encased is { } encased ? Loc.GetString(encased) : string.Empty),
        };
        return msg.ToArray();
    }

    protected static void Visible(VgSurgeryArgs args, string key)
    {
        args.Surgery.Visible(args, Loc.GetString(key + "-others", Msg(args)), Loc.GetString(key + "-self", Msg(args)));
    }

    protected static void Pain(VgSurgeryArgs args)
    {
        args.Surgery.Pain(args, Loc.GetString("vg-surgery-encased-pain", Msg(args)));
    }

    protected static void Crack(VgSurgeryArgs args, VgWoundType type, float damage)
    {
        var body = args.System<SharedVgBodySystem>();
        body.AddWound(args.Target, args.Affected, type, damage);
        body.Fracture(args.Target, args.Affected);
    }
}

/// <summary>
///     vg13 open_encased/saw.
/// </summary>
public sealed partial class VgSawEncasedStep : VgEncasedStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Limb?.Id == VgLimbs.Head && args.System<VgSpeciesSystem>().Get(args.Target)?.NoBones == true)
        {
            args.Surgery.Self(args, Loc.GetString("vg-surgery-no-skull", args.Surgery.MessageArgs(args)));
            return VgSurgeryUse.No;
        }

        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        return args.Affected.Open == 2 || args.System<VgSpeciesSystem>().Get(args.Target)?.NoSkin == true
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-saw-encased-begin");
        Pain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-saw-encased-end");
        args.Affected.Open = 2.5f;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-saw-encased-fail");
        Crack(args, VgWoundType.Cut, 20);
    }
}

/// <summary>
///     vg13 open_encased/retract: forcing the bone apart, which cracks it a tenth of the time.
/// </summary>
public sealed partial class VgRetractEncasedStep : VgEncasedStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) == VgSurgeryUse.Yes && args.Affected.Open == 2.5f ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-retract-encased-begin");
        Pain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-retract-encased-end");
        args.Affected.Open = 3;
        if (args.Random.Prob(10))
            args.System<SharedVgBodySystem>().Fracture(args.Target, args.Affected);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-retract-encased-fail");
        Crack(args, VgWoundType.Bruise, 20);
    }
}

/// <summary>
///     vg13 open_encased/close.
/// </summary>
public sealed partial class VgCloseEncasedStep : VgEncasedStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) == VgSurgeryUse.Yes && args.Affected.Open == 3 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-close-encased-begin");
        Pain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-close-encased-end");
        args.Affected.Open = 2.5f;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-close-encased-fail");
        Crack(args, VgWoundType.Bruise, 20);
    }
}

/// <summary>
///     vg13 open_encased/mend: gluing the sawn bone back together.
/// </summary>
public sealed partial class VgMendEncasedStep : VgEncasedStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return base.CanUse(args) == VgSurgeryUse.Yes && args.Affected.Open == 2.5f ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-mend-encased-begin");
        Pain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-mend-encased-end");
        args.Affected.Open = 2;
    }
}
