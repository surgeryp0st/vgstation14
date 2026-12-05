using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Gibbing;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     How much of a mob vg13's medical nanobots have made machine (<c>percent_machine</c>); the nanobots keep it on the
///     reagent, but one dose at a time is in the body, so the mob holds it here.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgNanobotsComponent : Component
{
    [DataField]
    public float PercentMachine;
}

/// <summary>
///     vg13 medical nanobots (and grey zeptobots): heal internal bleeding, set broken bones, stop bleeding, repair organs
///     by 5, then heal 5 of every damage type, using a bit of themselves up for each fix. Held above 5 units they start
///     turning the body machine, and past 20 they burst out of it.
/// </summary>
public sealed partial class VgMedNanobots : VgReagentEffect
{
    /// <summary>Grey zeptobots: greys can hold any amount; everyone else risks the cyber horror as with nanobots.</summary>
    [DataField]
    public List<string>? SafeSpecies;

    public override void Apply(VgReagentArgs args)
    {
        var entMan = args.EntityManager;
        var used = 0f;

        if (entMan.TryGetComponent(args.Target, out VgBodyComponent? body))
        {
            var bodies = args.System<SharedVgBodySystem>();
            var protos = IoCManager.Resolve<IPrototypeManager>();
            var ent = (args.Target, body);

            var internalWounds = 0;
            foreach (var limb in body.Limbs.Values)
            {
                foreach (var wound in limb.Wounds)
                {
                    if (protos.Index(wound.Prototype).Internal)
                        internalWounds++;
                }

                if ((limb.Status & VgLimbStatus.Broken) != 0)
                {
                    limb.Status &= ~(VgLimbStatus.Broken | VgLimbStatus.Splinted);
                    used += 0.1f;
                }

                if ((limb.Status & VgLimbStatus.Bleeding) != 0)
                {
                    limb.Status &= ~VgLimbStatus.Bleeding;
                    used += 0.1f;
                }
            }

            if (internalWounds > 0)
            {
                bodies.HealEveryWound(ent, 0, 0.8f);
                used += 0.25f * internalWounds;
            }

            foreach (var organ in body.Organs.Values)
            {
                if (organ.Damage <= 0)
                    continue;
                bodies.HealOrganDamage(ent, organ, 5);
                used += 0.1f;
            }

            entMan.Dirty(args.Target, body);
        }

        // M.getOxyLoss() || M.getBruteLoss() || ...: heals the mob, not the limbs.
        var damageable = args.System<DamageableSystem>();
        if (damageable.GetAllDamage(args.Target).GetTotal() > 0)
        {
            var spec = new DamageSpecifier();
            spec.DamageDict["Oxygen"] = -5;
            spec.DamageDict["Toxin"] = -5;
            spec.DamageDict["Clone"] = -5;
            damageable.TryChangeDamage(args.Target, spec, true, false);
            if (body != null)
                args.System<SharedVgBodySystem>().HealOverallDamage((args.Target, body), 5, 5);
            else
            {
                var heal = new DamageSpecifier();
                heal.DamageDict["Brute"] = -5;
                heal.DamageDict["Burn"] = -5;
                damageable.TryChangeDamage(args.Target, heal, true, false);
            }
            used += 0.25f;
        }

        if (used > 0)
            args.RemoveReagent(args.Reagent, used);

        if (SafeSpecies != null &&
            args.System<Content.Shared._VG.Species.VgSpeciesSystem>().Get(args.Target) is { } species &&
            SafeSpecies.Contains(species.ID))
            return;

        CyberHorror(args);
    }

    private static void CyberHorror(VgReagentArgs args)
    {
        var entMan = args.EntityManager;
        var nanobots = entMan.EnsureComponent<VgNanobotsComponent>(args.Target);
        var random = IoCManager.Resolve<IRobustRandom>();
        var popup = args.System<VgPopupSystem>();
        var volume = args.Volume.Float();

        if (volume >= 0.1f && volume <= 5)
        {
            if (nanobots.PercentMachine > 5)
            {
                nanobots.PercentMachine -= 1;
                if (random.Prob(0.2f))
                    popup.Self(args.Target, Loc.GetString("vg-nanobots-yourself"), null, Content.Shared.Popups.PopupType.Small);
            }
        }
        else if (volume >= 6 && volume <= 20)
        {
            nanobots.PercentMachine += 0.5f;
            if (random.Prob(0.2f))
                popup.Self(args.Target, Loc.GetString(random.Pick(new[] { "vg-nanobots-shift", "vg-nanobots-different" })), null);
            if (random.Prob(MathF.Min(1, nanobots.PercentMachine / 100)))
            {
                args.AddReagent?.Invoke(args.Reagent, 20);
                popup.Self(args.Target, Loc.GetString("vg-nanobots-lurch"), null);
            }
        }
        else if (volume >= 21)
        {
            // The cyber horror that bursts out isn't ported: no such mob yet.
            if (!IoCManager.Resolve<INetManager>().IsServer)
                return;
            popup.Self(args.Target, Loc.GetString("vg-nanobots-burst"), null);
            args.System<GibbingSystem>().Gib(args.Target);
        }
    }
}

/// <summary>
///     vg13 grey zeptobots on a human: <c>hallucination = dizziness = confused = 0</c>.
/// </summary>
public sealed partial class VgGreyZeptobotsCalm : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        var status = args.System<VgStatusSystem>();
        status.AddHallucination(args.Target, -status.GetHallucination(args.Target));
        status.SetDizzyAndConfused(args.Target, 0, 0);
    }
}
