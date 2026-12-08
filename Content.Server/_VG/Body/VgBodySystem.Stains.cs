using Content.Shared._VG.Body;
using Content.Shared._VG.Armor;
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
    [Dependency] private VgArmorSystem _vgArmor = default!;

    protected override void OnZoneHit(Entity<VgBodyComponent> ent, string zone, DamageSpecifier delta, EntityUid origin)
    {
        if (origin == ent.Owner || !delta.DamageDict.TryGetValue(VgDamageTranslation.Brute, out var brute) || brute <= 0)
            return;

        // vg13 bullet_act(): a hard brute shot sprays blood away from the shooter.
        if (delta.VgArmor is VgArmorType.Bullet or VgArmorType.Laser or VgArmorType.Energy)
            SprayFromShot(ent, zone, brute.Float(), delta.VgArmor.Value, origin);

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

        // vg13 human attacked_by(): and the floor (turf add_blood()), for a weapon's hit.
        if (delta.VgArmor is null or VgArmorType.Melee)
            BloodyFloor(ent, blood);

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

    /// <summary>
    ///     vg13 bullet_act(): <c>damage >= 15</c> brute, and the armour didn't take it (or 40%, or 25 damage or
    ///     more), sprays <c>damage / 5</c> tiles of blood away from where the shot came from.
    /// </summary>
    private void SprayFromShot(Entity<VgBodyComponent> ent, string zone, float damage, VgArmorType type, EntityUid origin)
    {
        if (damage < 15 || _species.Get(ent)?.NoBlood == true)
            return;

        var absorbed = _vgArmor.GetArmor(ent, VgLimbs.PartOf(zone), type).Armor > 0;
        if (absorbed && !Random.Prob(0.4f) && damage < 25)
            return;

        var direction = Direction.South;
        if (Exists(origin))
        {
            var from = _transform.GetWorldPosition(origin);
            var to = _transform.GetWorldPosition(ent);
            if ((to - from).LengthSquared() > 0.01f)
                direction = (to - from).GetDir();
        }

        _vgFloor.SprayBlood(ent, direction, damage / 5f, BloodColor(ent), BloodDna(ent));
    }

    /// <summary>
    ///     vg13 turf/simulated add_blood(): the blood already on the floor takes the victim's DNA; with none, a
    ///     splatter. Either way the floor has had blood on it.
    /// </summary>
    public void BloodyFloor(EntityUid mob, Color blood)
    {
        if (!_vgFloor.TryFloor(Transform(mob).Coordinates, out var tile))
            return;

        var dna = BloodDna(mob);
        var existing = _vgFloor.FindMess(tile.Value, Content.Server._VG.Cleaning.VgFloorSystem.Blood) ??
                       _vgFloor.FindMess(tile.Value, Content.Server._VG.Cleaning.VgFloorSystem.Splatter);
        if (existing is { } mess && TryComp<Content.Shared._VG.Cleaning.VgCleanableComponent>(mess, out var cleanable))
            _vgFloor.AddDna((mess, cleanable), dna);
        else
            _disease.BloodMess(_vgFloor.BloodSplatter(tile.Value, blood, dna, large: true), mob);
        _vgFloor.MarkBlood(tile.Value);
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
