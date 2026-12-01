namespace Content.Shared._VG.Body;

/// <summary>
///     What vg13 surgery steps do to limbs.
/// </summary>
public abstract partial class SharedVgBodySystem
{
    /// <summary>
    ///     Starts a predicted operation by <paramref name="user"/> on the body, so wound rolls and messages match on the
    ///     surgeon's client.
    /// </summary>
    public void BeginOperation(EntityUid uid, EntityUid user)
    {
        BeginPrediction(uid, user, 9);
    }

    /// <summary>
    ///     vg13 createwound(): a new wound on the limb, and the mob's totals to match.
    /// </summary>
    public void AddWound(Entity<VgBodyComponent> ent, VgLimb limb, VgWoundType type, float damage)
    {
        CreateWound(ent, limb, type, damage);
        Dirty(ent);
        WriteBackTotals(ent);
    }

    /// <summary>
    ///     vg13 clamp_wounds(): the limb stops bleeding and its open wounds are clamped.
    /// </summary>
    public void ClampWounds(Entity<VgBodyComponent> ent, VgLimb limb)
    {
        limb.Status &= ~VgLimbStatus.Bleeding;
        foreach (var wound in limb.Wounds)
        {
            if (!IsInternal(wound))
                wound.Clamped = true;
        }

        Dirty(ent);
    }

    /// <summary>
    ///     vg13 audible_scream(), from something the user's client predicts.
    /// </summary>
    public void ScreamPredicted(EntityUid uid, EntityUid? user)
    {
        Scream(uid);
    }

    /// <summary>
    ///     vg13 detatch_organ: the organ is cut loose and stops working, ready to come out.
    /// </summary>
    public void CutAwayOrgan(Entity<VgBodyComponent> ent, VgOrgan organ)
    {
        organ.CutAway = true;
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 attach_organ: a cut-loose organ is connected again.
    /// </summary>
    public void AttachOrgan(Entity<VgBodyComponent> ent, VgOrgan organ)
    {
        organ.CutAway = false;
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 remove_internal_organ(): the organ comes out, as an item in the surgeon's hands. Taking out a vital
    ///     organ kills.
    /// </summary>
    public void RemoveOrgan(Entity<VgBodyComponent> ent, VgOrgan organ, EntityUid? user)
    {
        if (!ent.Comp.Organs.Remove(organ.Id))
            return;

        Dirty(ent);

        // No predicted spawning in this engine version; the item comes from the server.
        if (Net.IsServer && organ.RemovedPrototype is { } proto)
        {
            var item = Spawn(proto, Transform(ent).Coordinates);
            var comp = EnsureComp<VgOrganItemComponent>(item);
            comp.Organ = organ.Id;
            comp.Data = new VgOrgan(organ) { CutAway = false };
            Dirty(item, comp);
            OrganRemoved(ent, organ, item, user);
        }

        if (organ.Vital)
            Kill(ent);
    }

    /// <summary>
    ///     vg13 replace_organ can_use(): why an organ item can't go into this limb, or null if it can.
    /// </summary>
    public string? CantInsert(Entity<VgBodyComponent> ent, Entity<VgOrganItemComponent> item, VgLimb limb)
    {
        var template = OrganTemplate(ent, item.Comp.Organ);
        var name = template != null ? Loc.GetString(template.Name) : item.Comp.Organ;
        var species = _species.Get(ent);
        if (template == null || species != null && !species.Organs.Contains(item.Comp.Organ))
            return Loc.GetString("vg-surgery-organ-wrong-species", ("organ", name));

        if (item.Comp.Health <= 0)
            return Loc.GetString("vg-surgery-organ-dead", ("organ", name));

        if (ent.Comp.Organs.ContainsKey(item.Comp.Organ))
            return Loc.GetString("vg-surgery-organ-present", ("target", ent.Owner), ("organ", name));

        if (template.Parent != limb.Id)
            return Loc.GetString("vg-surgery-organ-wrong-place", ("organ", name), ("limb", Loc.GetString(limb.Name)));

        return null;
    }

    /// <summary>
    ///     vg13 replace_organ end_step(): the organ goes in, cut loose until it's attached.
    /// </summary>
    public void InsertOrgan(Entity<VgBodyComponent> ent, Entity<VgOrganItemComponent> item)
    {
        var data = item.Comp.Data != null ? new VgOrgan(item.Comp.Data) : OrganTemplate(ent, item.Comp.Organ) is { } template ? new VgOrgan(template) : null;
        if (data == null)
            return;

        data.CutAway = true;
        ent.Comp.Organs[data.Id] = data;
        Dirty(ent);

        if (Net.IsServer)
        {
            OrganInserted(ent, data, item);
            QueueDel(item);
        }
    }

    /// <summary>
    ///     The body prototype's organ, as a fresh one would be.
    /// </summary>
    public VgOrgan? OrganTemplate(Entity<VgBodyComponent> ent, string id)
    {
        if (!Prototypes.TryIndex(ent.Comp.Prototype, out var proto))
            return null;

        foreach (var template in proto.Organs)
        {
            if (template.Id == id)
                return template;
        }

        return null;
    }

    /// <summary>
    ///     vg13 species.has_organ[]: whether this kind of body has the organ at all (whether or not it's in there now).
    /// </summary>
    public bool SpeciesHasOrgan(Entity<VgBodyComponent> ent, string id)
    {
        if (_species.Get(ent) is { } species)
            return species.Organs.Contains(id);

        return OrganTemplate(ent, id) != null;
    }

    /// <summary>
    ///     A working organ: there, and not cut loose.
    /// </summary>
    public bool HasWorkingOrgan(VgBodyComponent body, string id)
    {
        return body.Organs.TryGetValue(id, out var organ) && !organ.CutAway;
    }

    /// <summary>
    ///     vg13 feels_pain(): needs an attached brain (the species' own painlessness aside).
    /// </summary>
    public bool FeelsPain(EntityUid uid)
    {
        return !TryComp<VgBodyComponent>(uid, out var body) || body.Organs.Count == 0 || HasWorkingOrgan(body, VgOrgans.Brain);
    }

    /// <summary>
    ///     Called on the server when an organ comes out, with its item.
    /// </summary>
    protected virtual void OrganRemoved(Entity<VgBodyComponent> ent, VgOrgan organ, EntityUid item, EntityUid? user)
    {
    }

    /// <summary>
    ///     Called on the server when an organ item goes in, before it's deleted.
    /// </summary>
    protected virtual void OrganInserted(Entity<VgBodyComponent> ent, VgOrgan organ, EntityUid item)
    {
    }
}
