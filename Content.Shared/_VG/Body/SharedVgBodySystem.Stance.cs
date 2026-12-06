using Content.Shared.Gibbing;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Robust.Shared.Map;

namespace Content.Shared._VG.Body;

public abstract partial class SharedVgBodySystem
{
    /// <summary>
    ///     vg13 bodies' hands, named as SS14's human body named them.
    /// </summary>
    private static readonly (HandLocation Location, string Name)[] HandNames =
    {
        (HandLocation.Right, "right_hand"),
        (HandLocation.Left, "left_hand"),
    };

    private static readonly Direction[] AllDirections =
    {
        Direction.North, Direction.South, Direction.East, Direction.West,
        Direction.NorthEast, Direction.NorthWest, Direction.SouthEast, Direction.SouthWest,
    };

    /// <summary>
    ///     vg13 /obj/effect/gibspawner/human: the gib decals and the directions each one streaks off in.
    /// </summary>
    private static readonly (string Prototype, Direction[] Directions)[] HumanGibs =
    {
        ("VgGibsUp", new[] { Direction.North, Direction.NorthEast, Direction.NorthWest }),
        ("VgGibsDown", new[] { Direction.South, Direction.SouthEast, Direction.SouthWest }),
        ("VgGibs", new[] { Direction.West, Direction.NorthWest, Direction.SouthWest }),
        ("VgGibs", new[] { Direction.East, Direction.NorthEast, Direction.SouthEast }),
        ("VgGibs", AllDirections),
        ("VgGibs", AllDirections),
        ("VgGibsCore", Array.Empty<Direction>()),
    };

    private void InitializeStance()
    {
        SubscribeLocalEvent<VgBodyComponent, StandAttemptEvent>(OnStandAttempt);
        SubscribeLocalEvent<VgBodyComponent, BeingGibbedEvent>(OnGib);
    }

    /// <summary>
    ///     Brings the hands and the sprite in line with which limbs are still on.
    /// </summary>
    /// <param name="restore">Also show the layers of limbs that are on, after they've been put back.</param>
    public void UpdateLimbs(Entity<VgBodyComponent> ent, bool restore = false)
    {
        UpdateHands(ent);
        UpdateLimbVisuals(ent, restore);
    }

    /// <summary>
    ///     Hides the sprite layers of limbs that are gone, as SS14's body did for its parts. Humanoid appearance is
    ///     networked, so the server sets it.
    /// </summary>
    private void UpdateLimbVisuals(Entity<VgBodyComponent> ent, bool restore)
    {
        if (!Net.IsServer || !TryComp<HideableHumanoidLayersComponent>(ent, out var humanoid))
            return;

        // Shown first and hidden after, since an arm's layers include its hand.
        foreach (var visible in restore ? new[] { true, false } : new[] { false })
        {
            foreach (var limb in ent.Comp.Limbs.Values)
            {
                if (limb.IsExisting != visible || LimbLayer(limb.BodyPart) is not { } layer)
                    continue;
                // PREVENTEQUIP stands for "the limb is gone": no clothing hides layers through that slot.
                foreach (var sub in LimbLayers(layer))
                    _humanoid.SetLayerOcclusion((ent, humanoid), sub, !visible, SlotFlags.PREVENTEQUIP);
            }
        }

        // vg13 update_hair(): no hair or beard on a disfigured face or a husk.
        if (ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting)
        {
            var bald = head.Disfigured || ent.Comp.Husk;
            _humanoid.SetLayerOcclusion((ent, humanoid), HumanoidVisualLayers.Hair, bald, SlotFlags.PREVENTEQUIP);
            _humanoid.SetLayerOcclusion((ent, humanoid), HumanoidVisualLayers.FacialHair, bald, SlotFlags.PREVENTEQUIP);
        }
    }

    /// <summary>
    ///     A limb's layer and the ones that hang off it. SS14's <see cref="HumanoidVisualLayersExtension.Sublayers"/>
    ///     has nothing for hands and feet, which SS14 only lost along with the arm or leg.
    /// </summary>
    private static IEnumerable<HumanoidVisualLayers> LimbLayers(HumanoidVisualLayers layer)
    {
        return layer is HumanoidVisualLayers.LHand or HumanoidVisualLayers.RHand or HumanoidVisualLayers.LFoot or HumanoidVisualLayers.RFoot
            ? new[] { layer }
            : HumanoidVisualLayersExtension.Sublayers(layer);
    }

    private static HumanoidVisualLayers? LimbLayer(VgBodyParts part)
    {
        return part switch
        {
            VgBodyParts.Head => HumanoidVisualLayers.Head,
            VgBodyParts.ArmLeft => HumanoidVisualLayers.LArm,
            VgBodyParts.ArmRight => HumanoidVisualLayers.RArm,
            VgBodyParts.HandLeft => HumanoidVisualLayers.LHand,
            VgBodyParts.HandRight => HumanoidVisualLayers.RHand,
            VgBodyParts.LegLeft => HumanoidVisualLayers.LLeg,
            VgBodyParts.LegRight => HumanoidVisualLayers.RLeg,
            VgBodyParts.FootLeft => HumanoidVisualLayers.LFoot,
            VgBodyParts.FootRight => HumanoidVisualLayers.RFoot,
            _ => null,
        };
    }

    /// <summary>
    ///     Gives the body a hand for each vg13 hand that can grasp (vg13 can_grasp(): it and its arm are still on), and
    ///     takes away the others. Hands are networked, so the server keeps them.
    /// </summary>
    public void UpdateHands(Entity<VgBodyComponent> ent)
    {
        if (!Net.IsServer || !TryComp<HandsComponent>(ent, out var hands))
            return;

        foreach (var (location, name) in HandNames)
        {
            var has = false;
            var usable = false;
            foreach (var limb in ent.Comp.Limbs.Values)
            {
                if (!limb.CanGrasp || limb.Grasp != location)
                    continue;

                has = true;
                usable |= limb.IsExisting && (GetParent(ent.Comp, limb) is not { } parent || parent.IsExisting);
            }

            if (!has)
                continue;

            if (usable)
                _hands.AddHand((ent, hands), name, location);
            else
                _hands.RemoveHand((ent, hands), name);
        }
    }

    /// <summary>
    ///     vg13 check_stand_ability(): at least one leg has to be able to stand.
    /// </summary>
    public bool CanStand(VgBodyComponent body)
    {
        foreach (var limb in body.Limbs.Values)
        {
            if ((limb.BodyPart & VgBodyParts.Legs) != 0 && limb.CanStand && LegCanStand(body, limb))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 l_leg/r_leg can_stand(): a peg leg always can; a real one needs to be usable and have a usable foot.
    /// </summary>
    private bool LegCanStand(VgBodyComponent body, VgLimb leg)
    {
        if (leg.IsPeg)
            return true;

        var feet = false;
        foreach (var childId in leg.Children)
        {
            if (body.Limbs.TryGetValue(childId, out var child) && child.IsUsable)
                feet = true;
        }

        return feet && leg.IsUsable;
    }

    private void OnStandAttempt(Entity<VgBodyComponent> ent, ref StandAttemptEvent args)
    {
        if (!CanStand(ent.Comp))
            args.Cancel();
    }

    /// <summary>
    ///     vg13 update_canmove(): you fall over once you can't stand.
    /// </summary>
    private void UpdateStance(Entity<VgBodyComponent> ent)
    {
        if (!CanStand(ent.Comp) && !_standing.IsDown(ent.Owner))
            _standing.Down(ent);
    }

    /// <summary>
    ///     vg13 human default_gib(): every limb but the chest and groin comes off with a 100 - damage chance (the head
    ///     always), and the gibs fly. Server-side, since it spawns things and the body is deleted after.
    /// </summary>
    private void OnGib(Entity<VgBodyComponent> ent, ref BeingGibbedEvent args)
    {
        if (!Net.IsServer)
            return;

        BeginUnpredicted(ent);
        Kill(ent);

        foreach (var limb in ent.Comp.Limbs.Values)
        {
            if (limb.IsTorso || limb.DroppedSpawned)
                continue;

            var head = (limb.BodyPart & VgBodyParts.Head) != 0;
            if (!head && PredictedRandom.NextDouble() * 100 >= 100 - limb.Health)
                continue;

            if (DropLimb(ent, limb, true, message: false) is { } item)
                args.Giblets.Add(item);
        }

        var coords = Transform(ent).Coordinates;
        var color = BloodColor(ent);
        for (var i = 0; i < HumanGibs.Length; i++)
        {
            var (proto, directions) = HumanGibs[i];
            // vg13 gibamounts[6] = pick(0, 1, 2).
            var amount = i == 5 ? PredictedRandom.Next(0, 3) : 1;
            for (var j = 0; j < amount; j++)
            {
                var gib = Spawn(proto, coords);
                SpawnedGib(gib, color);
                args.Giblets.Add(gib);
                if (directions.Length > 0)
                    StreakGib(gib, directions[PredictedRandom.Next(directions.Length)]);
            }
        }
    }

    /// <summary>
    ///     The body's blood colour, for its gibs. Blood is server-side.
    /// </summary>
    protected virtual Color BloodColor(EntityUid uid)
    {
        return Color.FromHex("#A10808");
    }

    /// <summary>
    ///     vg13 surgery begin_step()'s blood: bloody_hands() and the tool's add_blood(), and with
    ///     <paramref name="body"/> bloody_body(). Stains are server-side.
    /// </summary>
    public virtual void SurgeryBlood(EntityUid patient, EntityUid surgeon, EntityUid? tool, bool body)
    {
    }

    /// <summary>
    ///     vg13 <c>item.blood_DNA[target's]</c>: the patient's blood on an item. Server-side.
    /// </summary>
    public virtual void BloodyItem(EntityUid patient, EntityUid item)
    {
    }

    /// <summary>
    ///     vg13 reagents.add_reagent() on a mob: into its blood. Server-side.
    /// </summary>
    public virtual void InjectIntoBlood(EntityUid uid, string reagent, float amount)
    {
    }

    protected virtual void SpawnedGib(EntityUid gib, Color blood)
    {
    }

    /// <summary>
    ///     vg13 streak(): the gib is thrown a tile that way.
    /// </summary>
    protected virtual void StreakGib(EntityUid gib, Direction direction)
    {
    }

    /// <summary>
    ///     Called on the server for each severed limb item, after it is spawned.
    /// </summary>
    protected virtual void LimbDropped(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid item)
    {
    }
}
