using Content.Shared._VG.Preferences;

namespace Content.Shared._VG.Body;

public abstract partial class SharedVgBodySystem
{
    /// <summary>
    ///     vg13 preferences copy_to(): the limbs and organs a character starts the round with. Nothing drops, bleeds or
    ///     is announced: the character never had them.
    /// </summary>
    public void ApplyPreferences(Entity<VgBodyComponent> ent, VgCharacterSettings settings)
    {
        foreach (var (id, choice) in settings.LimbChoices)
        {
            if (!ent.Comp.Limbs.TryGetValue(id, out var limb))
                continue;

            switch (choice)
            {
                case VgLimbChoice.Amputated:
                    limb.Status = VgLimbStatus.Destroyed;
                    limb.Amputated = true;
                    limb.DroppedSpawned = true;
                    SetAmputatedTree(ent.Comp, limb);
                    break;
                case VgLimbChoice.Prosthesis:
                    limb.Status = VgLimbStatus.Robot;
                    break;
                case VgLimbChoice.Peg:
                    limb.Status = VgLimbStatus.Peg;
                    break;
            }
        }

        foreach (var (id, choice) in settings.OrganChoices)
        {
            if (!ent.Comp.Organs.TryGetValue(id, out var organ))
                continue;

            if (choice == VgOrganChoice.Assisted)
            {
                // vg13 mechassist()
                organ.Robotic = 1;
                organ.MinBruisedDamage = 15;
                organ.MinBrokenDamage = 35;
            }
            else if (choice == VgOrganChoice.Mechanical)
            {
                organ.Robotic = 2;
            }
        }

        // A hand or foot below an amputated limb is gone too.
        foreach (var limb in ent.Comp.Limbs.Values)
        {
            if (limb.Amputated)
            {
                limb.Status |= VgLimbStatus.Destroyed;
                limb.DroppedSpawned = true;
            }
        }

        UpdateLimbs(ent);
        UpdateStance(ent);
        Dirty(ent);
        WriteBackTotals(ent);
    }
}
