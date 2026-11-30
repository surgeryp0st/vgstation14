namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 putting severed limbs back on (code/modules/organs/organ_external.dm attach(), fleshify(), peggify()).
/// </summary>
public abstract partial class SharedVgBodySystem
{
    /// <summary>
    ///     vg13 stump prepare end_step(): the stump is ready for a limb.
    /// </summary>
    public void MakeAttachable(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        limb.Status |= VgLimbStatus.Attachable;
        limb.Amputated = true;
        SetAmputatedTree(ent.Comp, limb);
        limb.Open = 0;
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 attach() with an organic limb: the limb and everything that came off with it go back on as they were,
    ///     with the organs inside them. A limb item that was never on a body goes on fresh.
    /// </summary>
    public void AttachLimb(Entity<VgBodyComponent> ent, VgLimb limb, Entity<VgLimbItemComponent> item)
    {
        Restore(limb, item.Comp.Data);
        foreach (var child in item.Comp.Children)
        {
            if (ent.Comp.Limbs.TryGetValue(child.Id, out var target))
                Restore(target, child);
        }

        // vg13 moves the item's organs into the body, replacing any of the same kind.
        foreach (var organ in item.Comp.Organs)
        {
            if (OrganTemplate(ent, organ.Id) != null)
                ent.Comp.Organs[organ.Id] = new VgOrgan(organ);
        }

        Attached(ent);
        if (Net.IsServer)
        {
            LimbAttached(ent, limb, item);
            QueueDel(item);
        }
    }

    /// <summary>
    ///     vg13 attach() with a peg limb (peggify()): only this limb, which stands but doesn't feel or bleed.
    /// </summary>
    public void AttachPeg(Entity<VgBodyComponent> ent, VgLimb limb, EntityUid peg)
    {
        Detach(limb);
        limb.Status = VgLimbStatus.Peg;
        limb.Wounds.Clear();
        limb.NumberWounds = 0;

        Attached(ent);
        if (Net.IsServer)
            QueueDel(peg);
    }

    /// <summary>
    ///     vg13 fleshify() and the attach() copy of the severed limb's state.
    /// </summary>
    private static void Restore(VgLimb limb, VgLimb? from)
    {
        Detach(limb);
        if (from == null)
        {
            limb.Status = VgLimbStatus.None;
            return;
        }

        limb.Status = from.Status & ~(VgLimbStatus.CutAway | VgLimbStatus.Destroyed | VgLimbStatus.Attachable);
        limb.BruteDamage = from.BruteDamage;
        limb.BurnDamage = from.BurnDamage;
        limb.Wounds = from.Wounds.ConvertAll(w => new VgWound(w));
        limb.NumberWounds = from.NumberWounds;
        limb.PermaInjury = from.PermaInjury;
        limb.InternallyBleeding = from.InternallyBleeding;
        limb.GermLevel = from.GermLevel;
    }

    /// <summary>
    ///     What every attach() clears: the stump's state.
    /// </summary>
    private static void Detach(VgLimb limb)
    {
        limb.Amputated = false;
        limb.DroppedSpawned = false;
        limb.Open = 0;
        limb.Stage = 0;
        limb.BruteDamage = 0;
        limb.BurnDamage = 0;
        limb.PermaInjury = 0;
        limb.InternallyBleeding = false;
    }

    /// <summary>
    ///     vg13 handle_organs(), update_body() and updatehealth() after attach().
    /// </summary>
    private void Attached(Entity<VgBodyComponent> ent)
    {
        UpdateLimbs(ent, restore: true);
        UpdateStance(ent);
        Dirty(ent);
        WriteBackTotals(ent);
    }

    /// <summary>
    ///     Called on the server when a severed limb goes back on, before its item is deleted.
    /// </summary>
    protected virtual void LimbAttached(Entity<VgBodyComponent> ent, VgLimb limb, Entity<VgLimbItemComponent> item)
    {
    }
}
