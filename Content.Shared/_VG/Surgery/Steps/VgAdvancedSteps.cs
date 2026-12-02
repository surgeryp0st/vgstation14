using Content.Shared._VG.Body;
using Content.Shared._VG.Random;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/other.dm (fix_vein), generic.dm (incision_manager, injectfoam) and bones.dm
// (bone_mender): patching internal bleeding, and the advanced tools.

/// <summary>
///     vg13 fix_vein: on a limb open to the bone, a fixOVein (or cable) patches every torn vein in it.
/// </summary>
public sealed partial class VgFixVeinStep : VgGenericStep
{
    public VgFixVeinStep()
    {
        Painful = false;
    }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        // vg13 fix_vein isn't a generic step: it only needs organs and an open limb with internal bleeding.
        if (args.Limb is not { } limb || (limb.Status & VgLimbStatus.Destroyed) != 0)
            return VgSurgeryUse.No;

        if (limb.Open < 2)
            return VgSurgeryUse.No;

        var body = Body(args);
        foreach (var wound in limb.Wounds)
        {
            if (body.IsInternal(wound))
                return VgSurgeryUse.Yes;
        }

        return VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-vein-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-unbearable-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-vein-end");
        Body(args).RemoveInternalWounds(args.Target, args.Affected);
        if (args.Random.Prob(40))
            args.Surgery.BloodyHands(args);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-fix-vein-fail");
        Body(args).ApplyDamage(args.Target, args.Affected.Id, 5, 0);
    }
}

/// <summary>
///     vg13 incision_manager: cuts, clamps and retracts in one go.
/// </summary>
public sealed partial class VgIncisionManagerStep : VgGenericStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        if (use == VgSurgeryUse.No || !HasSkin(args))
            return VgSurgeryUse.No;

        return args.Affected.Open == 0 && args.Zone != VgLimbs.Mouth ? use : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-incision-manager-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-incision-manager-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-incision-manager-end");
        var limb = args.Affected;
        limb.Open = 1;
        limb.Status |= VgLimbStatus.Bleeding;
        Body(args).AddWound(args.Target, limb, VgWoundType.Cut, 1);
        Body(args).ClampWounds(args.Target, limb);
        limb.Open = 2;
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-incision-manager-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 20);
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Burn, 15);
    }
}

/// <summary>
///     vg13 injectfoam: the C.L.O.T. injects all its biofoam, which stops bleeding while it lasts. It can be done at any
///     time, on any limb.
/// </summary>
public sealed partial class VgInjectFoamStep : VgGenericStep
{
    private static readonly SoundSpecifier InjectSound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");

    public const string Biofoam = "biofoam";

    public VgInjectFoamStep()
    {
        Painful = false;
    }

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (base.CanUse(args) == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        if (Species(args)?.NoBlood == true)
        {
            args.Surgery.Self(args, Msg(args, "vg-surgery-no-biofoam"));
            return VgSurgeryUse.No;
        }

        return VgSurgeryUse.Yes;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-inject-foam-begin");
        args.Surgery.Pain(args, Msg(args, "vg-surgery-inject-foam-pain"));
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-inject-foam-end");
        if (!args.EntityManager.TryGetComponent<VgClotComponent>(args.Tool, out var clot))
            return;

        // vg13 add_reagent(BIOFOAM, foam); the bloodstream is the server's.
        if (IoCManager.Resolve<INetManager>().IsServer && clot.Foam > 0)
            args.Surgery.InjectIntoBlood(args.Target, Biofoam, clot.Foam);
        args.System<SharedAudioSystem>().PlayPredicted(InjectSound, args.Target, args.User);

        // vg13 attack_self() then foam = 0: the tip flips back to vein repair.
        args.System<VgClotSystem>().Empty((args.Tool, clot));
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-inject-foam-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 5);
    }
}

/// <summary>
///     vg13 bone_mender: fuses a broken bone in one step.
/// </summary>
public sealed partial class VgBoneMenderStep : VgBoneStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        return OpenToBone(args) && args.Affected.Stage <= 5 && (args.Affected.Status & VgLimbStatus.Broken) != 0
            ? VgSurgeryUse.Yes
            : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-bone-mender-begin");
        Pain(args, "vg-surgery-bone-pain");
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-bone-mender-end");
        Mend(args);
    }

    public override void Fail(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-bone-mender-fail");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Bruise, 10);
    }
}
