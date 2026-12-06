using Content.Shared._VG.Body;
using Content.Shared._VG.Random;
using Content.Shared.Item;
using Content.Shared.Implants.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Surgery.Steps;

// vgstation13 code/modules/surgery/implant.dm: making room in a body cavity, putting an item in it, closing it, and
// taking things back out, implants and shrapnel included (vg13 affected.implants).

/// <summary>
///     vg13 /datum/surgery_step/cavity: on a limb open all the way (or a skinless species' unencased limb), not
///     bleeding.
/// </summary>
public abstract partial class VgCavityStep : VgGenericStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        if (args.Limb is not { } limb)
            return VgSurgeryUse.No;

        var open = limb.Open == (limb.Encased != null ? 3 : 2) || limb.Encased == null && Species(args)?.NoSkin == true;
        return open && (limb.Status & VgLimbStatus.Bleeding) == 0 ? VgSurgeryUse.Yes : VgSurgeryUse.No;
    }

    /// <summary>
    ///     vg13 get_max_wclass(): the biggest item the cavity takes.
    /// </summary>
    protected static int MaxSize(VgLimb limb)
    {
        return limb.Id switch
        {
            VgLimbs.Head => 1,
            VgLimbs.Chest => 3,
            VgLimbs.Groin => 2,
            _ => 0,
        };
    }

    /// <summary>
    ///     vg13 w_class from SS14's item sizes.
    /// </summary>
    protected static int Size(VgSurgeryArgs args, EntityUid item)
    {
        if (!args.EntityManager.TryGetComponent<ItemComponent>(item, out var comp))
            return int.MaxValue;

        return comp.Size.Id switch
        {
            "Tiny" => 1,
            "Small" => 2,
            "Normal" => 3,
            "Large" => 4,
            "Huge" => 5,
            _ => 6,
        };
    }

    /// <summary>
    ///     Strings with vg13 get_cavity(): "cranial", "thoracic", "abdominal".
    /// </summary>
    protected static (string, object)[] CavityArgs(VgSurgeryArgs args)
    {
        var msg = new List<(string, object)>(args.Surgery.MessageArgs(args)) { ("cavity", Loc.GetString("vg-surgery-cavity-name", ("cavity", args.Affected.Id))) };
        return msg.ToArray();
    }

    protected new static void Visible(VgSurgeryArgs args, string key)
    {
        args.Surgery.Visible(args, Loc.GetString(key + "-others", CavityArgs(args)), Loc.GetString(key + "-self", CavityArgs(args)));
    }

    protected static void CavityPain(VgSurgeryArgs args)
    {
        args.Surgery.Pain(args, Msg(args, "vg-surgery-cavity-pain"));
    }

    protected static void Scrape(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cavity-scrape");
        Body(args).AddWound(args.Target, args.Affected, VgWoundType.Cut, 20);
    }

    protected static bool IsServer => IoCManager.Resolve<INetManager>().IsServer;
}

/// <summary>
///     vg13 cavity/make_space.
/// </summary>
public sealed partial class VgMakeCavityStep : VgCavityStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        if (use == VgSurgeryUse.No || args.Affected.Cavity || Body(args).HiddenItem(args.Target, args.Affected) != null)
            return VgSurgeryUse.No;
        return use;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-make-cavity-begin");
        CavityPain(args);
        args.Affected.Cavity = true;
        args.EntityManager.Dirty(args.Target);
    }

    public override void End(VgSurgeryArgs args) => Visible(args, "vg-surgery-make-cavity-end");

    public override void Fail(VgSurgeryArgs args) => Scrape(args);
}

/// <summary>
///     vg13 cavity/close_space.
/// </summary>
public sealed partial class VgCloseCavityStep : VgCavityStep
{
    public override bool ToolWorks(VgSurgeryArgs args) => args.Surgery.IsHot(args.Tool);

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        return use != VgSurgeryUse.No && args.Affected.Cavity ? use : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-close-cavity-begin");
        CavityPain(args);
        args.Affected.Cavity = false;
        args.EntityManager.Dirty(args.Target);
    }

    public override void End(VgSurgeryArgs args) => Visible(args, "vg-surgery-close-cavity-end");

    public override void Fail(VgSurgeryArgs args) => Scrape(args);
}

/// <summary>
///     vg13 cavity/place_item: any item small enough for the cavity goes in, which closes it; a big one may tear a vein.
/// </summary>
public sealed partial class VgPlaceInCavityStep : VgCavityStep
{
    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        if (use == VgSurgeryUse.No)
            return VgSurgeryUse.No;

        var limb = args.Affected;
        var fits = limb.Cavity && Body(args).HiddenItem(args.Target, limb) == null &&
                   Size(args, args.Tool) <= MaxSize(limb);
        return fits ? use : VgSurgeryUse.No;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-place-cavity-begin");
        CavityPain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-place-cavity-end");
        var limb = args.Affected;
        if (Size(args, args.Tool) > MaxSize(limb) / 2f && args.Random.Prob(50))
        {
            args.Surgery.Self(args, Msg(args, "vg-surgery-place-cavity-tear"));
            Body(args).OpenVein(args.Target, limb, 15);
            args.Surgery.Pain(args, Msg(args, "vg-surgery-place-cavity-rip"));
        }

        if (IsServer)
            Body(args).Hide(args.Target, limb, args.Tool);
        limb.Cavity = false;
    }

    public override void Fail(VgSurgeryArgs args) => Scrape(args);
}

/// <summary>
///     vg13 cavity/implant_removal: whatever was hidden in the cavity comes out into the surgeon's hands, bloody.
///     A clumsy surgeon may find a surprise.
/// </summary>
public sealed partial class VgCavityRemovalStep : VgCavityStep
{
    /// <summary>
    ///     vg13 picks a rubber ducky, a cream pie, a joker card or a water flower full of blood; only the pie is in.
    /// </summary>
    [DataField]
    public List<string> ClownItems = new() { "FoodPieBananaCream" };

    public override VgSurgeryUse CanUse(VgSurgeryArgs args)
    {
        var use = base.CanUse(args);
        if (use == VgSurgeryUse.No || (args.Affected.Status & VgLimbStatus.CutAway) != 0)
            return VgSurgeryUse.No;

        // vg13: not while the brain is damaged (bone chips and hematoma come first).
        if (Body(args).TryGetOrgan(args.Target.AsNullable(), VgOrgans.Brain, out var brain) && brain.Damage > 0)
            return VgSurgeryUse.No;

        return use;
    }

    public override void Begin(VgSurgeryArgs args)
    {
        Visible(args, "vg-surgery-cavity-removal-begin");
        CavityPain(args);
    }

    public override void End(VgSurgeryArgs args)
    {
        var body = Body(args);
        var limb = args.Affected;

        // vg13: the last implant or bit of shrapnel to go in comes out first.
        var implants = body.ImplantsIn(args.Target, limb);
        if (implants.Count > 0)
        {
            var found = implants[^1];
            args.Surgery.Visible(args,
                Loc.GetString("vg-surgery-cavity-removal-found-others", CavityArgs(args)),
                Loc.GetString("vg-surgery-cavity-removal-implant-self", [.. CavityArgs(args), ("item", found)]));
            body.TakeOutImplant(args.Target, limb, args.User);
            return;
        }

        if (body.HiddenItem(args.Target, limb) != null)
        {
            Visible(args, "vg-surgery-cavity-removal-found");
            if (IsServer && body.TakeHidden(args.Target, limb, args.User) is { } item)
                body.BloodyItem(args.Target, item);
            return;
        }

        var clumsy = args.EntityManager.HasComponent<Content.Shared.Clumsy.Components.ClumsyGrabStatusEffectComponent>(args.User);
        if (clumsy && ClownItems.Count > 0 && args.Random.Prob(20))
        {
            Visible(args, "vg-surgery-cavity-removal-found");
            if (IsServer)
            {
                var surprise = args.EntityManager.SpawnEntity(ClownItems[args.Random.Next(ClownItems.Count)],
                    args.EntityManager.GetComponent<TransformComponent>(args.Target).Coordinates);
                args.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().PickupOrDrop(args.User, surprise);
                body.BloodyItem(args.Target, surprise);
            }

            return;
        }

        Visible(args, "vg-surgery-cavity-removal-nothing");
    }

    private static readonly SoundSpecifier Countdown = new SoundPathSpecifier("/Audio/_VG/Items/countdown.ogg",
        AudioParams.Default.WithVolume(-2.5f).WithVariation(0.125f));

    public override void Fail(VgSurgeryArgs args)
    {
        Scrape(args);

        // vg13: the first implant in may go off, more likely with a worse tool.
        var implants = Body(args).ImplantsIn(args.Target, args.Affected);
        if (implants.Count == 0 ||
            !args.EntityManager.HasComponent<SubdermalImplantComponent>(implants[0]) ||
            !args.Random.Prob(10 + 100 - args.Surgery.ToolQuality(this, args)))
        {
            return;
        }

        var message = Loc.GetString("vg-surgery-implant-beeps", CavityArgs(args));
        args.Surgery.Visible(args, message, message);
        if (!IsServer)
            return;

        args.System<SharedAudioSystem>().PlayPvs(Countdown, args.Target);
        var countdown = args.EntityManager.EnsureComponent<VgImplantCountdownComponent>(implants[0]);
        countdown.At = IoCManager.Resolve<IGameTiming>().CurTime + TimeSpan.FromSeconds(2.5);
    }
}
