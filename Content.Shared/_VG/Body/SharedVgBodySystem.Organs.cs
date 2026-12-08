using Content.Shared._VG.Damage;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Body;

public abstract partial class SharedVgBodySystem
{
    private static readonly ProtoId<DamageTypePrototype> ToxinDamage = "Poison";

    // vg13 process_accuracy for livers, and the kidney's every-10-ticks filtering.
    private const int KidneyInterval = 10;
    private const int FilterInterval = 5;

    public bool TryGetOrgan(Entity<VgBodyComponent?> ent, string id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out VgOrgan? organ)
    {
        organ = null;
        return Resolve(ent, ref ent.Comp, false) && ent.Comp.Organs.TryGetValue(id, out organ);
    }

    /// <summary>
    ///     vg13 <c>organ.damage += amount</c>, straight onto the organ (no robotic resistance, no pain).
    /// </summary>
    public void AdjustOrganDamage(Entity<VgBodyComponent> ent, VgOrgan organ, float amount)
    {
        organ.Damage = MathF.Max(0, organ.Damage + amount);
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 organ take_damage(): fully robotic organs shrug off a fifth of it.
    /// </summary>
    public void TakeOrganDamage(Entity<VgBodyComponent> ent, VgOrgan organ, float amount, bool silent = false)
    {
        organ.Damage += organ.Robotic == 2 ? amount * 0.8f : amount;
        Dirty(ent);

        if (!silent && ent.Comp.Limbs.TryGetValue(organ.Parent, out var parent))
            CustomPain(ent, Loc.GetString("vg-organ-hurts", ("limb", Loc.GetString(parent.Name))));
    }

    /// <summary>
    ///     vg13 <c>organ.damage = max(0, organ.damage - amount)</c>.
    /// </summary>
    public void HealOrganDamage(Entity<VgBodyComponent> ent, VgOrgan organ, float amount)
    {
        if (organ.Damage <= 0)
            return;

        organ.Damage = Math.Max(0, organ.Damage - amount);
        Dirty(ent);
    }

    /// <summary>
    ///     vg13 take_damage() on a limb: a heavy or sharp hit can reach an organ inside, which takes half of it.
    ///     Returns the brute left for the limb.
    /// </summary>
    private float DamageOrganInside(Entity<VgBodyComponent> ent, VgLimb limb, float brute, float sharp)
    {
        if (!(sharp > 0 && brute >= 5 || brute >= 10) || !Prob(5))
            return brute;

        var inside = new List<VgOrgan>();
        foreach (var organ in ent.Comp.Organs.Values)
        {
            if (organ.Parent == limb.Id)
                inside.Add(organ);
        }

        if (inside.Count == 0)
            return brute;

        TakeOrganDamage(ent, PredictedRandom.Pick(inside), brute / 2);
        return brute - brute / 2;
    }

    /// <summary>
    ///     vg13 organ process() for every internal organ, and brain damage, once per Life() tick.
    /// </summary>
    private void ProcessOrgans(Entity<VgBodyComponent> ent, int lifeTick)
    {
        var toxin = GetDamage(ent, VgDamageTranslation.Toxin);

        foreach (var organ in ent.Comp.Organs.Values)
        {
            // vg13 skips Life() for organs cut loose in surgery.
            if (organ.CutAway)
                continue;

            switch (organ.Id)
            {
                case VgOrgans.Kidneys:
                    // Healthy kidneys slowly filter out light toxin damage. Toxin filters do it twice as often, however
                    // much there is; their filtering of the blood runs server-side with metabolism (VgMetabolismSystem).
                    if (organ.Filter
                            ? lifeTick % FilterInterval == 0 && !organ.IsBroken
                            : lifeTick % KidneyInterval == 0 && toxin <= 15 && !organ.IsBroken)
                    {
                        _damageable.TryChangeDamage(ent.Owner, new DamageSpecifier(Prototypes.Index(ToxinDamage), -0.5f), true);
                    }
                    break;

                // The liver's handle_toxins() looks at the reagents in the blood, so it runs server-side with
                // metabolism (VgMetabolismSystem).

                case VgOrgans.Lungs:
                    ProcessLungs(ent, organ);
                    break;

                case VgOrgans.Eyes:
                    // Broken eyes can't see.
                    if (organ.IsBroken)
                        _status.Blind(ent, 12);
                    break;
            }
        }

        // vg13 has_eyes(): eyes taken out or cut loose see nothing, as broken ones don't.
        if (_species.Get(ent)?.Organs.Contains(VgOrgans.Eyes) != false && !HasWorkingOrgan(ent.Comp, VgOrgans.Eyes))
            _status.Blind(ent, 12);

        ProcessBrainLoss(ent);
    }

    /// <summary>
    ///     vg13 lungs process(): bruised lungs leave you gasping or coughing up blood.
    /// </summary>
    private void ProcessLungs(Entity<VgBodyComponent> ent, VgOrgan lungs)
    {
        if (!lungs.IsBruised)
            return;

        var chance = MathF.Min(50, (lungs.Damage - lungs.MinBruisedDamage) / lungs.MinBrokenDamage * 50);
        var name = IdentityOf(ent);
        if (Prob(chance))
        {
            VisibleMessage(ent, Loc.GetString("vg-organ-lungs-gasp", ("target", name)), Loc.GetString("vg-organ-lungs-gasp", ("target", name)), PopupType.Small);
            if (_status.GetLoseBreath(ent) <= 30)
                _status.AddLoseBreath(ent, 5);
        }
        else if (Prob(chance) && ent.Comp.HasBlood)
        {
            RemoveBlood(ent, 10);
            VisibleMessage(ent, Loc.GetString("vg-organ-lungs-cough", ("target", name)), Loc.GetString("vg-organ-lungs-cough", ("target", name)), PopupType.Small);
        }
    }

    /// <summary>
    ///     vg13 handle_disabilities() brain damage effects. Gibberish and drooling at 60 and up are the server's
    ///     (VgHumanLifeSystem), as speech is.
    /// </summary>
    private void ProcessBrainLoss(Entity<VgBodyComponent> ent)
    {
        var brain = ent.Comp.BrainLoss;
        if (brain <= 0)
            return;

        // vg13 avoids stunlocks: none of it while paralysed.
        if (_status.ParalysisTicks(ent) > 1)
            return;

        if (brain > 50 && Prob(1.5f))
        {
            CustomPain(ent, Loc.GetString("vg-brain-legfail"));
            _status.Knockdown(ent, 3);
        }
        else if (brain > 35 && Prob(1.5f))
        {
            if (_hands.GetActiveItem(ent.Owner) != null)
            {
                CustomPain(ent, Loc.GetString("vg-brain-handfail"));
                _hands.TryDrop(ent.Owner, checkActionBlocker: false);
            }
        }
        else if (brain > 15 && Prob(1.5f))
        {
            // vg13 brain_eyeblur(): only when the eyes aren't blurred already.
            if (_status.GetBlur(ent) <= 0)
            {
                CustomPain(ent, Loc.GetString("vg-brain-eyeblur"));
                _status.Blur(ent, 10);
            }
        }
        else if (Prob(2))
        {
            CustomPain(ent, Loc.GetString("vg-brain-numb"));
        }
    }

    /// <summary>
    ///     vg13 adjustBrainLoss(), capped at twice max health.
    /// </summary>
    public void AdjustBrainLoss(Entity<VgBodyComponent?> ent, float amount)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.BrainLoss = Math.Clamp(ent.Comp.BrainLoss + amount, 0, 200);
        Dirty(ent);
    }

    private float GetDamage(EntityUid uid, string type)
    {
        return TryComp<DamageableComponent>(uid, out var damageable) &&
               _damageable.GetAllDamage((uid, damageable)).DamageDict.TryGetValue(type, out var value)
            ? value.Float()
            : 0;
    }

    private EntityUid IdentityOf(EntityUid uid)
    {
        return Content.Shared.IdentityManagement.Identity.Entity(uid, EntityManager);
    }
}
