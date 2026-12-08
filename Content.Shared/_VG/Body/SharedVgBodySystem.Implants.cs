using System.Linq;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Implants;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 organ_external implants: implants go into the limb the implanter aimed at (the head for implants you start
///     with), bullets leave shrapnel in the limb they hit, surgery takes them out again, and they're lost with the limb.
/// </summary>
public abstract partial class SharedVgBodySystem
{
    [Dependency] private MetaDataSystem _implantMeta = default!;

    private const string EmbeddedContainerPrefix = "vg-embedded-";
    private static readonly EntProtoId Shrapnel = "VgShrapnel";

    private void InitializeImplants()
    {
        SubscribeLocalEvent<VgBodyComponent, AddImplantAttemptEvent>(OnAddImplantAttempt);
        SubscribeLocalEvent<VgBodyComponent, EntInsertedIntoContainerMessage>(OnImplantInserted);
    }

    /// <summary>
    ///     vg13 implant insert(): into the limb the implanter is aimed at, which has to be there.
    /// </summary>
    private void OnAddImplantAttempt(Entity<VgBodyComponent> ent, ref AddImplantAttemptEvent args)
    {
        var vgImplant = CompOrNull<VgImplantComponent>(args.Implant);
        if (VgImplantCaseSystem.Broken(vgImplant) || CompOrNull<VgPaxImplantComponent>(args.Implant)?.Alive == true)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-implant-broken"), args.User);
            args.Cancel();
            return;
        }

        // vg13 implanter/compressed/attack(): nothing to compress yet.
        if (HasComp<VgCompressedImplantComponent>(args.Implant) &&
            EntityManager.System<VgImplantCaseSystem>().CompressedItem(args.Implant) == null)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-implanter-compressed-empty"), args.User);
            args.Cancel();
            return;
        }

        var zone = EntityManager.System<VgCombatSystem>().GetZone(args.User);
        if (!TryGetLimbForZone((ent, ent.Comp), zone, out var limb) || !limb.IsExisting)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-implant-no-limb"), args.User);
            args.Cancel();
            return;
        }

        if (vgImplant != null)
            vgImplant.Implanter = args.User;

        var inLimb = EnsureComp<VgInLimbComponent>(args.Implant);
        inLimb.Limb = limb.Id;
        Dirty(args.Implant, inLimb);
    }

    private void OnImplantInserted(Entity<VgBodyComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (Timing.ApplyingState || args.Container.ID != ImplanterComponent.ImplantSlotId)
            return;

        // Implants nobody aimed (the ones you start with) go in the head, as vg13's outfits put them.
        var fresh = !HasComp<VgInLimbComponent>(args.Entity);
        var inLimb = EnsureComp<VgInLimbComponent>(args.Entity);
        if (fresh)
            inLimb.Limb = VgLimbs.Head;
        inLimb.Since = Timing.CurTime;
        Dirty(args.Entity, inLimb);
    }

    /// <summary>
    ///     vg13 affected.implants: the implants and shrapnel in a limb, first in first.
    /// </summary>
    public List<EntityUid> ImplantsIn(EntityUid body, VgLimb limb)
    {
        var found = new List<(EntityUid Item, TimeSpan Since)>();
        if (TryComp<ImplantedComponent>(body, out var implanted))
        {
            foreach (var implant in implanted.ImplantContainer.ContainedEntities)
            {
                var inLimb = CompOrNull<VgInLimbComponent>(implant);
                if ((inLimb?.Limb ?? VgLimbs.Head) == limb.Id)
                    found.Add((implant, inLimb?.Since ?? TimeSpan.Zero));
            }
        }

        if (_cavityContainers.TryGetContainer(body, EmbeddedContainerPrefix + limb.Id, out var embedded))
        {
            foreach (var item in embedded.ContainedEntities)
                found.Add((item, CompOrNull<VgInLimbComponent>(item)?.Since ?? TimeSpan.Zero));
        }

        return found.OrderBy(f => f.Since).Select(f => f.Item).ToList();
    }

    /// <summary>
    ///     vg13 bullet embed: <c>new /obj/item/weapon/shard/shrapnel</c> in the limb hit, named after the bullet and the
    ///     gun it came from. Server-side.
    /// </summary>
    public void EmbedShrapnel(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid shot)
    {
        if (!Net.IsServer)
            return;

        var shrapnel = Spawn(Shrapnel, Transform(ent).Coordinates);
        var meta = MetaData(shrapnel);
        _implantMeta.SetEntityName(shrapnel, Loc.GetString("vg-shrapnel-name", ("shot", Name(shot))), meta);
        if (CompOrNull<ProjectileComponent>(shot)?.Weapon is { } gun && Exists(gun))
        {
            _implantMeta.SetEntityDescription(shrapnel,
                Loc.GetString("vg-shrapnel-desc", ("desc", meta.EntityDescription), ("gun", Name(gun))), meta);
        }

        Embed(ent, limb, shrapnel);
        BloodyItem(ent, shrapnel);
    }

    /// <summary>
    ///     vg13 <c>organ.implants += W</c> for anything that isn't an implant.
    /// </summary>
    public void Embed(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid item)
    {
        var inLimb = EnsureComp<VgInLimbComponent>(item);
        inLimb.Limb = limb.Id;
        inLimb.Since = Timing.CurTime;
        Dirty(item, inLimb);

        var container = _cavityContainers.EnsureContainer<Container>(ent, EmbeddedContainerPrefix + limb.Id);
        _cavityContainers.Insert(item, container);
    }

    /// <summary>
    ///     vg13 implant_removal end_step(): the last thing to go in comes out. An implant (vg13 imp.remove()) goes into
    ///     the surgeon's hands, anything else onto the floor. Server-side.
    /// </summary>
    public EntityUid? TakeOutImplant(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid user)
    {
        var implants = ImplantsIn(ent, limb);
        if (implants.Count == 0 || !Net.IsServer)
            return null;

        var taken = implants[^1];
        RemComp<VgInLimbComponent>(taken);
        if (HasComp<SubdermalImplantComponent>(taken) && TryComp<ImplantedComponent>(ent, out var implanted))
        {
            _cavityContainers.Remove(taken, implanted.ImplantContainer, force: true);
            _hands.PickupOrDrop(user, taken);
        }
        else
        {
            _cavityContainers.TryRemoveFromContainer(taken, force: true);
        }

        return taken;
    }

    /// <summary>
    ///     vg13 get_visible_implants(1): what's stuck in the limbs and big enough to see and pull out by hand. Not
    ///     implants, not shrapnel, nothing tiny.
    /// </summary>
    public List<(EntityUid Item, VgLimb Limb)> VisibleEmbedded(Entity<VgBodyComponent> ent)
    {
        var found = new List<(EntityUid, VgLimb)>();
        foreach (var limb in ent.Comp.Limbs.Values)
        {
            if (!_cavityContainers.TryGetContainer(ent, EmbeddedContainerPrefix + limb.Id, out var embedded))
                continue;

            foreach (var item in embedded.ContainedEntities)
            {
                if (HasComp<SubdermalImplantComponent>(item) || MetaData(item).EntityPrototype?.ID == Shrapnel.Id)
                    continue;

                if (CompOrNull<Content.Shared.Item.ItemComponent>(item)?.Size.Id == "Tiny")
                    continue;

                found.Add((item, limb));
            }
        }

        return found;
    }

    /// <summary>
    ///     The end of vg13 yank_out_object(): it lands on the floor, the pain adds 10 to the shock, and one time in ten
    ///     a vein tears. Server-side.
    /// </summary>
    public bool YankOut(Entity<VgBodyComponent> ent, EntityUid user, EntityUid item)
    {
        if (!Net.IsServer)
            return false;

        var found = VisibleEmbedded(ent).Find(e => e.Item == item);
        if (found.Item == default)
            return false;

        var limbName = Loc.GetString(found.Limb.Name);
        var itemName = Name(item);
        if (user == ent.Owner)
        {
            VisibleMessage(ent, Loc.GetString("vg-yank-self-others", ("user", user), ("item", itemName), ("limb", limbName)),
                Loc.GetString("vg-yank-self-self", ("item", itemName), ("limb", limbName)));
        }
        else
        {
            VisibleMessage(ent, Loc.GetString("vg-yank-others", ("user", user), ("target", ent.Owner), ("item", itemName), ("limb", limbName)),
                Loc.GetString("vg-yank-target", ("user", user), ("item", itemName), ("limb", limbName)));
        }

        RemComp<VgInLimbComponent>(item);
        _cavityContainers.TryRemoveFromContainer(item, force: true);
        _status.AdjustShockStage(ent, 10);
        // vg13: pinned -= selection, and with nothing left pinning them, anchored = 0.
        var yanked = new Content.Shared._VG.Movement.VgYankedOutEvent(item);
        RaiseLocalEvent(ent, ref yanked);

        if (CreatePredictedRandom(ent, 11).NextDouble() < 0.1)
        {
            OpenVein(ent, found.Limb, 15);
            CustomPain(ent, Loc.GetString("vg-yank-vein", ("limb", limbName), ("item", itemName)));
            Dirty(ent);
        }

        return true;
    }

    /// <summary>
    ///     vg13 droplimb(): <c>for(var/implant in implants) qdel(implant)</c>.
    /// </summary>
    private void DestroyImplants(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        if (!Net.IsServer)
            return;

        foreach (var implant in ImplantsIn(ent, limb))
            QueueDel(implant);
    }

    /// <summary>
    ///     vg13 rejuvenate(): shrapnel and the like drop on the floor; real implants stay.
    /// </summary>
    private void DropEmbedded(Entity<VgBodyComponent> ent)
    {
        if (!Net.IsServer)
            return;

        foreach (var limb in ent.Comp.Limbs.Values)
        {
            if (!_cavityContainers.TryGetContainer(ent, EmbeddedContainerPrefix + limb.Id, out var embedded))
                continue;

            foreach (var item in embedded.ContainedEntities.ToList())
            {
                RemComp<VgInLimbComponent>(item);
                _cavityContainers.TryRemoveFromContainer(item, force: true);
            }
        }
    }
}
