using Content.Shared._VG.Body;
using Content.Shared._VG.Damage;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.Random;

namespace Content.Server._VG.Body;

/// <summary>
///     vg13's blood stains from fights (code/modules/mob/living/carbon/human/human_defense.dm, attacked_by()): a brute
///     hit on a bleeding limb bloodies the weapon, and one time in three the victim's headgear (head hits) or suit
///     and uniform (chest hits) and, if they're adjacent, the attacker's clothes and hands.
/// </summary>
public sealed partial class VgBodySystem
{
    [Dependency] private InventorySystem _vgStainInventory = default!;

    protected override void OnZoneHit(Entity<VgBodyComponent> ent, string zone, DamageSpecifier delta, EntityUid origin)
    {
        if (origin == ent.Owner || !delta.DamageDict.TryGetValue(VgDamageTranslation.Brute, out var brute) || brute <= 0)
            return;

        if (!TryGetLimbForZone((ent, ent.Comp), zone, out var limb) || !limb.IsOrganic ||
            (limb.Status & VgLimbStatus.Bleeding) == 0)
        {
            return;
        }

        var blood = BloodColor(ent);
        // Whoever fired a shot may be gone by the time it lands.
        var attacker = Exists(origin);
        if (attacker && _hands.GetActiveItem(origin) is { } weapon)
            Stain(weapon, blood);

        if (!Random.Prob(0.33f))
            return;

        if (attacker && Transform(origin).Coordinates.TryDistance(EntityManager, Transform(ent).Coordinates, out var distance) &&
            distance <= 1.5f)
        {
            StainBody(origin, blood);
            StainHands(origin, blood);
        }

        switch (zone)
        {
            case VgLimbs.Head:
                StainSlot(ent, "mask", blood);
                StainSlot(ent, "head", blood);
                if (Random.Prob(0.33f))
                    StainSlot(ent, "eyes", blood);
                break;
            case VgLimbs.Chest:
                StainBody(ent, blood);
                break;
        }
    }

    public override void SurgeryBlood(EntityUid patient, EntityUid surgeon, EntityUid? tool, bool body)
    {
        if (_species.Get(patient)?.NoBlood == true)
            return;

        var blood = BloodColor(patient);
        StainHands(surgeon, blood);
        if (tool != null)
            Stain(tool.Value, blood);
        if (body)
            StainBody(surgeon, blood);
    }

    public override void BloodyItem(EntityUid patient, EntityUid item)
    {
        if (_species.Get(patient)?.NoBlood != true)
            Stain(item, BloodColor(patient));
    }

    public override void InjectIntoBlood(EntityUid uid, string reagent, float amount)
    {
        if (amount <= 0 || !TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return;

        _bloodstream.TryAddToBloodstream((uid, bloodstream),
            new Content.Shared.Chemistry.Components.Solution(reagent, Content.Shared.FixedPoint.FixedPoint2.New(amount)));
    }

    /// <summary>
    ///     vg13 bloody_body(): the suit and uniform.
    /// </summary>
    public void StainBody(EntityUid mob, Color blood)
    {
        StainSlot(mob, "outerClothing", blood);
        StainSlot(mob, "jumpsuit", blood);
    }

    /// <summary>
    ///     vg13 bloody_hands(): the gloves, or the bare hands.
    /// </summary>
    public void StainHands(EntityUid mob, Color blood)
    {
        if (_vgStainInventory.TryGetSlotEntity(mob, "gloves", out var gloves))
            Stain(gloves.Value, blood);
        else
            Stain(mob, blood);
    }

    private void StainSlot(EntityUid mob, string slot, Color blood)
    {
        if (_vgStainInventory.TryGetSlotEntity(mob, slot, out var item))
            Stain(item.Value, blood);
    }

    public void Stain(EntityUid uid, Color blood)
    {
        var stain = EnsureComp<VgBloodStainedComponent>(uid);
        stain.Color = blood;
        Dirty(uid, stain);
    }
}
