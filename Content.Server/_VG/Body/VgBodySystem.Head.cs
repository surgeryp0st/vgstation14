using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared.Interaction;
using Content.Shared._VG.Medical;
using Robust.Server.Player;
using Robust.Shared.Random;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    /// <summary>vg13 head attackby(): a scalpel, a shard or a large knife (not the butcher's).</summary>
    private static readonly string[] HeadCutters = { "VgScalpel", "ShardBase", "VgKitchenKnife" };

    /// <summary>vg13 head attackby(): a circular saw, the butcher's cleaver or a hatchet (SS14's saw counts as one).</summary>
    private static readonly string[] HeadSaws = { "VgCircularSaw", "VgButchersCleaver", "HydroponicsToolHatchet", "Saw" };

    [Dependency] private SharedAudioSystem _headAudio = default!;
    [Dependency] private IPlayerManager _headPlayers = default!;

    private static readonly SoundSpecifier HeadShockSound = new SoundPathSpecifier("/Audio/_VG/weapons/electriczap.ogg");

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

        if (HasComp<VgHealthAnalyzerComponent>(args.Used))
        {
            args.Handled = true;
            ShockHead(ent, args.User, args.Used);
            return;
        }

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

    /// <summary>
    ///     vg13 head attackby() with a health analyzer: a small shock shows whether anyone is still in there.
    /// </summary>
    private void ShockHead(Entity<VgLimbItemComponent> ent, EntityUid user, EntityUid analyzer)
    {
        var head = VgHtml.Escape(Name(ent));
        HeadChat(user, Loc.GetString("vg-head-shock", ("tool", VgHtml.Escape(Name(analyzer))), ("head", head)));
        _headAudio.PlayPvs(HeadShockSound, ent);

        if (!ent.Comp.Organs.Exists(o => o.Id == VgOrgans.Brain))
        {
            HeadChat(user, Loc.GetString("vg-head-shock-no-brain", ("head", head)));
            return;
        }

        string response;
        if (!_mind.TryGetMind(ent, out _, out var mind))
            response = "vg-head-shock-unresponsive";
        else if (mind.CurrentEntity == ent.Owner && _headPlayers.TryGetSessionById(mind.UserId, out _))
            response = "vg-head-shock-twitch";
        else if (EntityManager.System<Content.Server._VG.Cloning.VgCloningConsoleSystem>().GhostReenterAlert(mind))
            response = "vg-head-shock-blank";
        else
            response = "vg-head-shock-unresponsive";

        HeadChat(user, Loc.GetString(response, ("head", head), ("part", Random.Pick(new[] { "The eyes", "The jaw", "The ears" }))));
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
