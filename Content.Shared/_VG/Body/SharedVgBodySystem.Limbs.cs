using System.Linq;
using Content.Shared._VG.Life;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Body;

public abstract partial class SharedVgBodySystem
{
    private static readonly SoundSpecifier FractureSound = new SoundCollectionSpecifier("VgFracture");
    private static readonly SoundSpecifier GibSound = new SoundPathSpecifier("/Audio/Effects/gib3.ogg");
    private static readonly EntProtoId PegLimb = "VgPegLimb";

    private void OnLifeTick(Entity<VgBodyComponent> ent, ref VgLifeTickEvent args)
    {
        // A mob's own client predicts its Life() tick.
        BeginPrediction(ent, ent, 4);

        // vg13 handle_organs() and handle_blood() are skipped in_stasis.
        if (!args.InStasis)
        {
            foreach (var limb in ent.Comp.Limbs.Values)
            {
                if (limb.Wounds.Count == 0 && limb.Health <= 0 && limb.Status == VgLimbStatus.None)
                    continue;

                ProcessLimb(ent, limb);
            }

            HandleBleeding(ent);
            HandleBlood(ent);
        }

        HandlePulse(ent, args.LifeTick);
        if (!args.InStasis)
            ProcessOrgans(ent, args.LifeTick);
        UpdateStance(ent);

        Dirty(ent);
        WriteBackTotals(ent);
    }

    /// <summary>
    ///     vg13 /datum/organ/external/process().
    /// </summary>
    private void ProcessLimb(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        UpdateWounds(ent, limb);

        if ((limb.Status & VgLimbStatus.Destroyed) != 0)
        {
            if (!limb.DroppedSpawned && _limbsCanBreak)
                DropLimb(ent, limb);
            return;
        }

        if (GetParent(ent.Comp, limb) is { } parent && (parent.Status & VgLimbStatus.Destroyed) != 0)
        {
            limb.Status |= VgLimbStatus.Destroyed;
            return;
        }

        if (_bonesCanBreak && limb.IsOrganic && limb.BruteDamage > limb.MinBrokenDamage * _organHealthMultiplier)
            Fracture(ent, limb);

        if (!limb.IsBroken)
            limb.PermaInjury = 0;

        ProcessGrasp(ent, limb);
    }

    /// <summary>
    ///     vg13 mutate(): the limb grows wrong and is no use any more.
    /// </summary>
    public void Mutate(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        limb.Status |= VgLimbStatus.Mutated;
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 fracture().
    /// </summary>
    public void Fracture(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        if ((limb.Status & VgLimbStatus.Broken) != 0)
            return;

        VisibleMessage(ent,
            Loc.GetString("vg-limb-fracture-others", ("target", ent.Owner)),
            Loc.GetString("vg-limb-fracture-self", ("limb", Loc.GetString(limb.Name))),
            PopupType.LargeCaution);

        Scream(ent);
        _audio.PlayPredicted(FractureSound, ent, PredictingUser);

        limb.Status |= VgLimbStatus.Broken;
        limb.PermaInjury = limb.BruteDamage;
        var random = Content.Shared._VG.Random.VgPredictedRandom.Create(Timing.CurTick, GetNetEntity(ent).Id, (int) limb.BodyPart);
        limb.BrokenDescription = BrokenDescriptions[random.Next(BrokenDescriptions.Length)];
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 fracture(): <c>broken_description = pick("broken", "fracture", "hairline fracture")</c>.
    /// </summary>
    private static readonly string[] BrokenDescriptions = { "broken", "fracture", "hairline fracture" };

    /// <summary>
    ///     vg13 process_grasp(): you can't keep holding things with a broken arm or hand.
    /// </summary>
    private void ProcessGrasp(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        if (limb.Grasp is not { } location || !limb.IsOrganic || !limb.IsBroken)
            return;

        if (!TryGetHand(ent, location, out var hand) || _hands.HandIsEmpty(ent.Owner, hand))
            return;

        if (!_hands.TryDrop(ent.Owner, hand, checkActionBlocker: false))
            return;

        var message = Loc.GetString("vg-limb-drop-broken", ("target", ent.Owner), ("limb", Loc.GetString(limb.Name)));
        VisibleMessage(ent, message, message);
    }

    /// <summary>
    ///     vg13 droplimb(): severs the limb (and everything attached to it).
    /// </summary>
    /// <returns>The severed limb item, on the server.</returns>
    public EntityUid? DropLimb(Entity<VgBodyComponent> ent, VgLimb limb, bool force = false, bool spawnLimb = true, bool message = true)
    {
        if (limb.DroppedSpawned || limb.IsTorso)
            return null;

        if (force)
            limb.Status |= VgLimbStatus.Destroyed;

        if ((limb.Status & VgLimbStatus.Destroyed) == 0)
            return null;

        limb.DroppedSpawned = true;
        SetAmputatedTree(ent.Comp, limb);

        // No predicted spawning in this engine version; the client gets the limb item from the server.
        EntityUid? item = null;
        // vg13 generate_dropped_organ(): a peg limb comes off as the peg.
        var dropped = limb.IsPeg ? PegLimb : limb.DroppedPrototype;
        if (spawnLimb && dropped is { } proto && Net.IsServer)
        {
            item = Spawn(proto, Transform(ent).Coordinates);
            if (TryComp<VgLimbItemComponent>(item, out var limbItem))
                FillLimbItem(ent, limb, (item.Value, limbItem));
            LimbDropped(ent, limb, item.Value);
        }

        // Everything attached comes off with it; the severed limb item stands in for the whole lot.
        foreach (var childId in limb.Children)
        {
            if (ent.Comp.Limbs.TryGetValue(childId, out var child))
                DropLimb(ent, child, true, spawnLimb: false, message: false);
        }

        DestroyImplants(ent, limb);

        limb.Status &= ~(VgLimbStatus.Broken | VgLimbStatus.Bleeding | VgLimbStatus.Splinted |
                         VgLimbStatus.Dead | VgLimbStatus.Malfunctioning);
        limb.BruteDamage = 0;
        limb.BurnDamage = 0;
        limb.PermaInjury = 0;
        limb.Wounds.Clear();
        limb.NumberWounds = 0;
        // vg13 op_stage.head_reattach starts over; bone surgery on a limb that's gone is moot.
        limb.Stage = 0;

        if (limb.Grasp is { } location && TryGetHand(ent, location, out var hand))
            _hands.TryDrop(ent.Owner, hand, checkActionBlocker: false);

        DropSlots(ent, limb);

        if ((limb.BodyPart & VgBodyParts.Legs) != 0)
        {
            VisibleMessage(ent, null, Loc.GetString("vg-limb-lost-leg"), PopupType.LargeCaution);
            _status.Knockdown(ent, 5);
        }

        UpdateLimbs(ent);
        UpdateStance(ent);

        if (message && spawnLimb)
        {
            var limbName = Loc.GetString(limb.Name);
            VisibleMessage(ent,
                Loc.GetString("vg-limb-severed-others", ("target", ent.Owner), ("limb", limbName)),
                Loc.GetString("vg-limb-severed-self", ("limb", limbName)),
                PopupType.LargeCaution);
        }

        Dirty(ent);

        if (limb.Vital)
            Kill(ent);

        return item;
    }

    /// <summary>
    ///     vg13 droplimb() slots_to_drop: what's worn on the limb comes off with it (a head takes the glasses, mask, hat
    ///     and headset; a hand the gloves and handcuffs; a foot the shoes), unless another limb still holds the slot
    ///     (has_organ_for_slot(): one hand keeps gloves on, one foot shoes; cuffs need both hands). Server only.
    /// </summary>
    private void DropSlots(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        if (!Net.IsServer)
            return;

        var head = (limb.BodyPart & VgBodyParts.Head) != 0;
        var hand = (limb.BodyPart & VgBodyParts.Hands) != 0;
        var foot = (limb.BodyPart & VgBodyParts.Feet) != 0;

        if (head)
        {
            foreach (var slot in new[] { "eyes", "mask", "head", "ears" })
                _inventory.TryUnequip(ent, slot, silent: true, force: true);
        }

        if (hand)
        {
            if (!HasLimb(ent.Comp, VgBodyParts.HandLeft) && !HasLimb(ent.Comp, VgBodyParts.HandRight))
                _inventory.TryUnequip(ent, "gloves", silent: true, force: true);

            // Handcuffs need both hands: they fall off.
            if (TryComp<Content.Shared.Cuffs.Components.CuffableComponent>(ent, out var cuffable))
            {
                foreach (var cuffs in cuffable.Container.ContainedEntities.ToList())
                    _cuffable.Uncuff((ent, cuffable), null, cuffs);
            }
        }

        if (foot && !HasLimb(ent.Comp, VgBodyParts.FootLeft) && !HasLimb(ent.Comp, VgBodyParts.FootRight))
            _inventory.TryUnequip(ent, "shoes", silent: true, force: true);
    }

    private static bool HasLimb(VgBodyComponent body, VgBodyParts part)
    {
        foreach (var limb in body.Limbs.Values)
        {
            if ((limb.BodyPart & part) != 0 && limb.IsExisting)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 /obj/item/organ/external/New(): the severed limb keeps the limb's state (less ORGAN_CUT_AWAY and
    ///     ORGAN_DESTROYED), the limbs attached to it, and copies of the organs inside. Called before the limb is
    ///     cleared.
    /// </summary>
    private void FillLimbItem(Entity<VgBodyComponent> ent, VgLimb limb, Entity<VgLimbItemComponent> item)
    {
        var subtree = new List<VgLimb>();
        CollectSubtree(ent.Comp, limb, subtree);

        item.Comp.Data = Severed(subtree[0]);
        item.Comp.Children = subtree.Skip(1).Select(Severed).ToList();

        var ids = subtree.Select(l => l.Id).ToHashSet();
        item.Comp.Organs = ent.Comp.Organs.Values
            .Where(o => o.Parent != null && ids.Contains(o.Parent))
            .Select(o => new VgOrgan(o))
            .ToList();
        item.Comp.Species = _species.Get(ent)?.ID;

        Dirty(item);
    }

    private static VgLimb Severed(VgLimb limb)
    {
        var copy = new VgLimb(limb);
        copy.Status &= ~(VgLimbStatus.CutAway | VgLimbStatus.Destroyed);
        return copy;
    }

    private void CollectSubtree(VgBodyComponent body, VgLimb limb, List<VgLimb> into)
    {
        into.Add(limb);
        foreach (var childId in limb.Children)
        {
            // Limbs already gone came off on their own and aren't part of this one any more.
            if (body.Limbs.TryGetValue(childId, out var child) && !child.DroppedSpawned)
                CollectSubtree(body, child, into);
        }
    }

    /// <summary>
    ///     vg13 explode(): the limb is blown to bits, leaving nothing to reattach.
    /// </summary>
    public void ExplodeLimb(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        if (limb.IsPeg)
        {
            DropLimb(ent, limb, true);
            return;
        }

        var limbName = Loc.GetString(limb.Name);
        var variant = PredictedRandom.Next(1, 4);
        var key = limb.IsRobotic && variant > 1 ? $"vg-limb-explode-robotic-{variant}" : $"vg-limb-explode-{variant}";
        var message = Loc.GetString(key, ("target", ent.Owner), ("limb", limbName));
        VisibleMessage(ent, message, message, PopupType.LargeCaution);

        if (!limb.IsRobotic)
            _audio.PlayPredicted(GibSound, ent, PredictingUser);

        DropLimb(ent, limb, true, spawnLimb: false, message: false);
    }

    private void SetAmputatedTree(VgBodyComponent body, VgLimb limb)
    {
        foreach (var childId in limb.Children)
        {
            if (!body.Limbs.TryGetValue(childId, out var child))
                continue;

            child.Amputated = true;
            SetAmputatedTree(body, child);
        }
    }

    /// <summary>
    ///     vg13 handle_blood() bleeding: open wounds, stumps and incisions drip blood every Life() tick.
    /// </summary>
    private void HandleBleeding(Entity<VgBodyComponent> ent)
    {
        if (!ent.Comp.HasBlood)
            return;

        var bloodMax = 0f;
        foreach (var limb in ent.Comp.Limbs.Values)
        {
            if ((limb.Status & VgLimbStatus.Bleeding) == 0 || !limb.IsOrganic)
                continue;

            foreach (var wound in limb.Wounds)
            {
                if (IsBleeding(wound))
                    bloodMax += wound.Damage / 4;
            }

            // Missing a limb entirely.
            if ((limb.Status & VgLimbStatus.Destroyed) != 0 && (limb.Status & VgLimbStatus.Gauzed) == 0 && !limb.Amputated)
                bloodMax += 20;

            if (limb.Open > 0)
                bloodMax += 2;
        }

        bloodMax *= BloodlossSpeedMultiplier;
        if (bloodMax > 0)
            RemoveBlood(ent, bloodMax * CalcBloodLoss(ent));
    }

    /// <summary>
    ///     vg13 calcbloodloss()'s reagents and cryo: hyperzine thins the blood, inaprovaline and bicaridine thicken it,
    ///     clotting agent and biofoam stop bleeding, feverfew overrides them, and below 170 K nothing bleeds. The
    ///     bloodstream is the server's.
    /// </summary>
    protected virtual float BloodLossReagents(EntityUid uid, float factor)
    {
        return factor;
    }

    /// <summary>
    ///     vg13 calcbloodloss(): how fast you're losing blood right now, 1 being normal.
    /// </summary>
    private float CalcBloodLoss(EntityUid uid)
    {
        var factor = 1f;

        // Lying down slows blood loss.
        if (_standing.IsDown(uid))
            factor -= 0.3f;

        return MathF.Max(0, BloodLossReagents(uid, factor));
    }


    private bool TryGetHand(EntityUid uid, HandLocation location, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? hand)
    {
        hand = null;
        if (!TryComp<HandsComponent>(uid, out var hands))
            return false;

        foreach (var (id, candidate) in hands.Hands)
        {
            if (candidate.Location != location)
                continue;

            hand = id;
            return true;
        }

        return false;
    }
}
