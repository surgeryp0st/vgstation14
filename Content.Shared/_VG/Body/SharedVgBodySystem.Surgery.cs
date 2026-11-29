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
}
