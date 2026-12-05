using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    /// <summary>vg13 head attackby(): a scalpel, a shard or a large knife (not the butcher's).</summary>
    private static readonly string[] HeadCutters = { "VgScalpel", "ShardBase", "VgKitchenKnife" };

    /// <summary>vg13 head attackby(): a circular saw, the butcher's cleaver or a hatchet (SS14's saw counts as one).</summary>
    private static readonly string[] HeadSaws = { "VgCircularSaw", "VgButchersCleaver", "HydroponicsToolHatchet", "Saw" };

    private void InitializeHead()
    {
        SubscribeLocalEvent<VgLimbItemComponent, InteractUsingEvent>(OnHeadInteractUsing);
    }

    /// <summary>
    ///     vg13 /obj/item/organ/external/head attackby(): cut it open, saw the skull, cut the brain loose, saw through
    ///     the spine, and the brain comes out with the mind in it.
    /// </summary>
    private void OnHeadInteractUsing(Entity<VgLimbItemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Limb != "head")
            return;

        var cuts = IsAny(args.Used, HeadCutters) && !IsAny(args.Used, "VgButchersCleaver");
        var saws = IsAny(args.Used, HeadSaws);
        if (!cuts && !saws)
            return;

        args.Handled = true;
        var brain = ent.Comp.Organs.Find(o => o.Id == VgOrgans.Brain);
        if (brain == null)
        {
            HeadChat(args.User, Loc.GetString("vg-head-no-brain"));
            return;
        }

        string? step = (cuts, ent.Comp.BrainOpStage) switch
        {
            (true, 0) => "cut",
            (true, 2) => "sever-brain",
            (false, 1) => "saw",
            (false, 3) => "sever-spine",
            _ => null,
        };

        if (step == null)
            return;

        var owner = VgHtml.Escape(ent.Comp.OwnerName ?? Name(ent));
        var tool = VgHtml.Escape(Name(args.Used));
        _vgPopup.Visible(args.User,
            VgHtml.ToMarkup(Loc.GetString($"vg-head-{step}-others", ("user", VgHtml.Escape(Name(args.User))),
                ("owner", owner), ("tool", tool))),
            VgHtml.ToMarkup(Loc.GetString($"vg-head-{step}-self", ("owner", owner), ("tool", tool))),
            null);

        ent.Comp.BrainOpStage = step switch
        {
            "cut" => 1,
            "saw" => 2,
            "sever-brain" => 3,
            _ => 4,
        };

        if (ent.Comp.BrainOpStage == 4)
        {
            ent.Comp.Organs.Remove(brain);
            if (brain.RemovedPrototype is { } proto)
            {
                var item = Spawn(proto, Transform(ent).Coordinates);
                var comp = EnsureComp<VgOrganItemComponent>(item);
                comp.Organ = brain.Id;
                comp.Data = new VgOrgan(brain) { CutAway = false };
                Dirty(item, comp);
                _metaData.SetEntityName(item, Loc.GetString("vg-organ-brain-name", ("owner", ent.Comp.OwnerName ?? Name(ent))));
                MoveMind(ent, item);
            }
        }

        Dirty(ent);
    }

    private bool IsAny(EntityUid uid, params string[] ids)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;

        foreach (var (id, _) in Prototypes.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (Array.IndexOf(ids, id) >= 0)
                return true;
        }

        return false;
    }

    private void HeadChat(EntityUid user, string html)
    {
        _vgPopup.Self(user, VgHtml.ToMarkup(html), null);
    }
}
