using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Suicide;
using Content.Shared._VG.Body;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Atmos;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.Gibbing;
using Content.Shared.Humanoid;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease.Effects;

// vg13 code/modules/virus2/effect/stage_4.dm. Not here yet: Dead Ear Syndrome (vg13's ear_deaf), Stubborn Brain
// Syndrome (vg13's zombies), Arachnogenesis (vg13's spiderlings), Babel Syndrome (languages), Heart Attack Syndrome
// (the heart mob), Afflictus Emittus (the eye beam) and Loneliness Syndrome (hiding everyone from the host's screen).
// The restricted cyborg, MoMMI, xenomorph and wendigo symptoms belong to the predefined diseases.

public sealed class VgEffectSpaceAdapt : VgDiseaseEffect
{
    public override string Id => "spaceadapt";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
    public override float BaseChance => 10;
    public override float MaxChance => 25;

    // vg13 HAZARD_LOW_PRESSURE: 20 kPa.
    private const float HazardLowPressure = 20;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var air = args.EntMan.System<AtmosphereSystem>().GetContainingMixture(mob);
        if (air != null && air.Pressure >= HazardLowPressure)
            return;

        foreach (var reagent in new[] { "dexalinp", "leporazine", "bicaridine" })
        {
            if (system.ChemicalAmount(mob, reagent) < 10)
                system.AddChemical(mob, reagent, 4);
        }

        if (system.Random.Prob(0.2f))
            system.EmoteLine(mob, "vg-disease-emote-exhale");

        var bodies = args.EntMan.System<SharedVgBodySystem>();
        if (args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body) &&
            bodies.TryGetOrgan((mob, body), VgOrgans.Lungs, out var lungs))
        {
            bodies.HealOrganDamage((mob, body), lungs, lungs.Damage);
        }
    }
}

public sealed class VgEffectMintToxin : VgDiseaseEffect
{
    public override string Id => "minttoxin";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.ChemicalAmount(args.Mob, "minttoxin") >= 5)
            return;

        args.System.Self(args.Mob, "vg-disease-mint");
        args.System.AddChemical(args.Mob, "minttoxin", 5);
    }
}

public sealed class VgEffectGibbingtons : VgDiseaseEffect
{
    public override string Id => "gibbingtons";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    private float _gibChance = 20;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.Random.Prob(MathF.Min(1, _gibChance / 100)))
        {
            args.System.Self(args.Mob, "vg-disease-gib");
            args.EntMan.System<GibbingSystem>().Gib(args.Mob);
            return;
        }

        args.System.Self(args.Mob, "vg-disease-gib-warning");
        _gibChance += args.System.Random.Next(9, 16);
    }

    protected override void ResetCopy() => _gibChance = 20;
}

public sealed class VgEffectRadian : VgDiseaseEffect
{
    public override string Id => "radian";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;
    public override float MaxMultiplier => 3;

    public override void Activate(VgEffectArgs args) => args.EntMan.System<VgRadiationSystem>().Add(args.Mob, 2 * args.Multiplier);
}

public sealed class VgEffectSuicide : VgDiseaseEffect
{
    public override string Id => "suicide";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    // vg13 attempt_suicide(1, 0): not while knocked out, unable to move or restrained.
    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (args.EntMan.System<MobStateSystem>().IsIncapacitated(mob) ||
            args.EntMan.System<VgStatusSystem>().IsAsleep(mob) ||
            args.EntMan.System<SharedCuffableSystem>().IsCuffed(mob))
        {
            return;
        }

        args.EntMan.System<SuicideSystem>().Suicide(mob);
    }
}

public sealed class VgEffectKillerToxins : VgDiseaseEffect
{
    public override string Id => "killertoxins";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;
    public override float MaxMultiplier => 5;

    public VgEffectKillerToxins() => Multiplier = 3;

    public override void Activate(VgEffectArgs args)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Toxin"] = 5 * args.Multiplier;
        args.System.Damage(args.Mob, damage);
    }
}

/// <summary>
///     vg13 Reverse Pattern Syndrome: at least 350 K, a 10% scramble of the structural enzymes, and 10 clone damage.
/// </summary>
public sealed class VgEffectDna : VgDiseaseEffect
{
    public override string Id => "dna";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (args.EntMan.TryGetComponent<Content.Shared.Temperature.Components.TemperatureComponent>(mob, out var temp) &&
            temp.Temperature < 350)
        {
            args.EntMan.System<SharedTemperatureSystem>().VgSetTemperature((mob, temp), 350);
        }

        if (args.EntMan.TryGetComponent<VgDnaComponent>(mob, out var dna))
            args.EntMan.System<VgGeneticsSystem>().Scramble((mob, dna), false, 0.1f);

        var damage = new DamageSpecifier();
        damage.DamageDict["Clone"] = 10;
        args.System.Damage(mob, damage);
    }
}

/// <summary>
///     vg13 Shutdown Syndrome: an arm or leg dies (and what hangs off it), and 15 toxin per strength. Curing it brings
///     them all back.
/// </summary>
public sealed class VgEffectOrgans : VgDiseaseEffect
{
    // vg13 picks the right leg twice and the left one never.
    private static readonly string[] Limbs = { VgLimbs.RightArm, VgLimbs.LeftArm, VgLimbs.RightLeg, VgLimbs.RightLeg };

    public override string Id => "organs";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (!args.System.IsHuman(mob) || !args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body))
            return;

        if (body.Limbs.TryGetValue(args.System.Random.Pick(Limbs), out var limb) && (limb.Status & VgLimbStatus.Dead) == 0)
        {
            Kill(body, limb);
            args.System.Self(mob, "vg-disease-organs", ("limb", Loc.GetString(limb.Name)));
            args.EntMan.Dirty(mob, body);
        }

        Multiplier = MathF.Max(1, Multiplier);
        var damage = new DamageSpecifier();
        damage.DamageDict["Toxin"] = 15 * Multiplier;
        args.System.Damage(mob, damage);
    }

    private static void Kill(VgBodyComponent body, VgLimb limb)
    {
        limb.Status |= VgLimbStatus.Dead;
        foreach (var child in limb.Children)
        {
            if (body.Limbs.TryGetValue(child, out var c))
                c.Status |= VgLimbStatus.Dead;
        }
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (!args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body))
            return;

        foreach (var limb in body.Limbs.Values)
        {
            limb.Status &= ~VgLimbStatus.Dead;
        }

        args.EntMan.Dirty(args.Mob, body);
    }
}

/// <summary>
///     vg13 Longevity Syndrome: mends broken bones (30% each a tick) and heals 5 of every damage per strength; curing it
///     hits back as hard. vg13's ageing on the cure isn't ported.
/// </summary>
public sealed class VgEffectImmortal : VgDiseaseEffect
{
    public override string Id => "immortal";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (args.System.IsHuman(mob) && args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body))
        {
            var mended = false;
            foreach (var limb in body.Limbs.Values)
            {
                if ((limb.Status & VgLimbStatus.Broken) == 0 || !args.System.Random.Prob(0.3f))
                    continue;

                args.System.Self(mob, "vg-disease-immortal-bones", ("limb", Loc.GetString(limb.Name)));
                limb.Status &= ~VgLimbStatus.Broken;
                mended = true;
            }

            if (mended)
                args.EntMan.Dirty(mob, body);
        }

        args.System.Damage(mob, AllDamage(-5 * args.Multiplier));
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (args.System.IsHuman(args.Mob))
            args.System.Self(args.Mob, "vg-disease-immortal-off");
        args.System.Damage(args.Mob, AllDamage(5 * args.Multiplier));
    }

    private static DamageSpecifier AllDamage(float amount)
    {
        var damage = new DamageSpecifier();
        foreach (var type in new[] { "Brute", "Burn", "Toxin", "Oxygen" })
        {
            damage.DamageDict[type] = amount;
        }

        return damage;
    }
}

/// <summary>
///     vg13 Fragile Bones Syndrome: every limb breaks 30 damage sooner (at 5 at least) while it lasts.
/// </summary>
public sealed class VgEffectBones : VgDiseaseEffect
{
    public override string Id => "bones";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    private Dictionary<string, float> _original = new();

    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.IsHuman(args.Mob) || !args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body))
            return;

        foreach (var (id, limb) in body.Limbs)
        {
            _original.TryAdd(id, limb.MinBrokenDamage);
            limb.MinBrokenDamage = MathF.Max(5, limb.MinBrokenDamage - 30);
        }

        args.EntMan.Dirty(args.Mob, body);
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (!args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body))
            return;

        foreach (var (id, original) in _original)
        {
            if (body.Limbs.TryGetValue(id, out var limb))
                limb.MinBrokenDamage = original;
        }

        _original.Clear();
        args.EntMan.Dirty(args.Mob, body);
    }

    protected override void ResetCopy() => _original = new();
}

/// <summary>
///     vg13 Spontaneous Cellular Collapse: 10 polytrinic acid, a shake, and a cut and a fracture on about half the limbs.
/// </summary>
public sealed class VgEffectScc : VgDiseaseEffect
{
    public override string Id => "scc";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (!system.IsHuman(mob) || !args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body))
            return;

        system.AddChemical(mob, "PolytrinicAcid", 10);
        system.Self(mob, "vg-disease-scc");
        system.ShakeCamera(mob, (int) (5 * args.Multiplier));

        var bodies = args.EntMan.System<SharedVgBodySystem>();
        foreach (var limb in body.Limbs.Values.ToList())
        {
            if (!limb.IsExisting || !system.Random.Prob(0.5f))
                continue;

            bodies.AddWound((mob, body), limb, VgWoundType.Cut, system.Random.Pick(new[] { 2, 4, 6, 8, 10 }));
            bodies.Fracture((mob, body), limb);
        }
    }
}

/// <summary>
///     vg13 Necrosis: a slab of the host's meat falls off, or about half their limbs do, or their skin ruptures (and 30%
///     of the time sloughs off for good, leaving a skellington).
/// </summary>
public sealed class VgEffectNecrosis : VgDiseaseEffect
{
    public override string Id => "necrosis";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (!system.IsHuman(mob) || !args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body))
            return;

        var bodies = args.EntMan.System<SharedVgBodySystem>();
        switch (system.Random.Next(1, 4))
        {
            case 1:
                system.Self(mob, "vg-disease-necrosis-meat");
                var meat = args.EntMan.SpawnAtPosition("FoodMeatHuman", args.EntMan.GetComponent<TransformComponent>(mob).Coordinates);
                args.EntMan.System<MetaDataSystem>().SetEntityName(meat,
                    Loc.GetString("vg-disease-necrosis-meat-name", ("name", args.EntMan.GetComponent<MetaDataComponent>(mob).EntityName)));
                system.Drip(mob, 5);
                break;

            case 2:
                foreach (var limb in body.Limbs.Values.ToList())
                {
                    if (limb.IsExisting && limb.Parent != null && system.Random.Prob(0.5f))
                        bodies.DropLimb((mob, body), limb, force: true);
                }

                break;

            case 3:
                if (system.IsSpecies(mob, "Skellington"))
                    break;

                system.Self(mob, "vg-disease-necrosis-skin");
                foreach (var limb in body.Limbs.Values.ToList())
                {
                    if (limb.IsExisting && system.Random.Prob(0.5f))
                        bodies.AddWound((mob, body), limb, VgWoundType.Cut, system.Random.Pick(new[] { 2, 4, 6, 8, 10 }));
                }

                if (system.Random.Prob(0.3f) && args.EntMan.TryGetComponent<VgDnaComponent>(mob, out var dna))
                {
                    system.After(TimeSpan.Zero, mob, () =>
                    {
                        if (args.EntMan.System<VgGeneticsSystem>().ChangeSpecies((mob, dna), "Skeleton") is { } skeleton)
                            system.Self(skeleton, "vg-disease-necrosis-bones");
                    });
                }

                break;
        }
    }
}

public sealed class VgEffectFizzle : VgDiseaseEffect
{
    public override string Id => "fizzle";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args)
    {
        args.System.EmoteLine(args.Mob, args.System.Random.Prob(0.5f) ? "vg-disease-emote-sniffle" : "vg-disease-emote-throat");
    }
}

public sealed class VgEffectDelightful : VgDiseaseEffect
{
    public override string Id => "delightful";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-delightful");
        if (args.System.ChemicalAmount(args.Mob, "DoctorsDelight") < 1)
            args.System.AddChemical(args.Mob, "DoctorsDelight", 1);
    }
}

/// <summary>
///     vg13 Blattogenesis Effect (/datum/disease2/effect/spawn/roach): the host throws up live cockroaches.
/// </summary>
public sealed class VgEffectSpawnRoach : VgDiseaseEffect
{
    private static readonly SoundSpecifier Splat = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");

    public override string Id => "spawn_roach";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args)
    {
        args.EntMan.System<SharedAudioSystem>().PlayPvs(Splat, args.Mob);
        args.EntMan.SpawnAtPosition("MobCockroach", args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
        args.System.EmoteLine(args.Mob, "vg-disease-emote-roach");
    }
}

/// <summary>
///     vg13 Biolobulin Effect: a ball of unstable goo carrying the host's pathogens appears in their hand.
/// </summary>
public sealed class VgEffectOrbWeapon : VgDiseaseEffect
{
    public override string Id => "orbweapon";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args)
    {
        var goo = args.EntMan.SpawnAtPosition("VgUnstableGoo", args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
        args.System.ContaminateWithAll(goo, args.Mob);
        args.EntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().PickupOrDrop(args.Mob, goo, animate: false);
    }
}

/// <summary>
///     vg13 Toxin Sublimation: 100 moles of plasma onto the host's tile.
/// </summary>
public sealed class VgEffectPlasma : VgDiseaseEffect
{
    public override string Id => "plasma";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var air = args.EntMan.System<AtmosphereSystem>().GetContainingMixture(args.Mob, excite: true);
        if (air == null)
            return;

        air.AdjustMoles(Gas.Plasma, 100);
        args.System.Self(args.Mob, args.System.Random.Prob(0.1f) ? "vg-disease-plasma-plume" : "vg-disease-plasma");
    }
}

/// <summary>
///     vg13 Gregarious Impetus: with at least strength living people in sight within 5 tiles, the host heals brain
///     damage, gets oxycodone and the symptom gets greedier; alone, brain damage, paralysis and a humbler symptom.
/// </summary>
public sealed class VgEffectGregarious : VgDiseaseEffect
{
    public override string Id => "gregarious";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxChance => 25;
    public override float MaxMultiplier => 4;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var others = system.InRange<VgBodyComponent>(mob, 5)
            .Count(o => o.Owner != mob && args.EntMan.System<Content.Shared.Examine.ExamineSystemShared>().InRangeUnOccluded(mob, o.Owner, 5));

        var bodies = args.EntMan.System<SharedVgBodySystem>();
        if (others >= Multiplier)
        {
            system.Self(mob, "vg-disease-gregarious-happy");
            bodies.AdjustBrainLoss(mob, -Multiplier);
            system.AddChemical(mob, "oxycodone", Multiplier);
            if (Multiplier < MaxMultiplier)
                Multiplier += 0.15f;
            return;
        }

        system.Self(mob, "vg-disease-gregarious-alone");
        bodies.AdjustBrainLoss(mob, Multiplier / 2);
        var status = args.EntMan.System<VgStatusSystem>();
        status.Paralyse(mob, Multiplier);
        status.Knockdown(mob, Multiplier);
        status.Stun(mob, Multiplier);
        if (Multiplier > 1)
            Multiplier -= 0.3f;
    }
}

/// <summary>
///     vg13 Harlequin Ichthyosis: ever thicker skin, taking less brute (5% up to 50%) as it grows by 10 strength a tick;
///     past 80 it hampers breathing and past 90 it splits and bleeds. vg13's heat-retention side isn't ported.
/// </summary>
public sealed class VgEffectThickSkin : VgDiseaseEffect
{
    public override string Id => "thick_skin";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float BaseChance => 10;
    public override float MaxMultiplier => 100;

    private bool _skip;
    private float _bruteSubtracted;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (system.HasNoSkin(mob) || !args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body))
        {
            _skip = true;
            return;
        }

        body.BruteModifier += _bruteSubtracted;
        var m = Multiplier;
        string message;
        if (m <= 30)
        {
            message = m <= 10 ? "vg-disease-thick-skin-1" : m <= 20 ? "vg-disease-thick-skin-2" : "vg-disease-thick-skin-3";
            _bruteSubtracted = 0.05f;
        }
        else if (m <= 50)
        {
            message = m <= 40 ? "vg-disease-thick-skin-4" : "vg-disease-thick-skin-5";
            _bruteSubtracted = 0.1f;
        }
        else if (m <= 70)
        {
            message = m <= 60 ? "vg-disease-thick-skin-6" : "vg-disease-thick-skin-7";
            _bruteSubtracted = 0.25f;
        }
        else
        {
            message = m <= 80 ? "vg-disease-thick-skin-8" : m <= 90 ? "vg-disease-thick-skin-9" : "vg-disease-thick-skin-10";
            if (m > 90)
                system.Drip(mob, 10);
            if (m > 80)
                args.EntMan.System<VgStatusSystem>().AddLoseBreath(mob, system.Random.Next(1, 6));
            _bruteSubtracted = 0.5f;
        }

        system.Self(mob, message);
        body.BruteModifier -= _bruteSubtracted;
        args.EntMan.Dirty(mob, body);
        Multiplier = MathF.Min(Multiplier + 10, MaxMultiplier);
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (_skip)
            return;

        if (args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body))
        {
            body.BruteModifier += _bruteSubtracted;
            args.EntMan.Dirty(args.Mob, body);
        }

        _bruteSubtracted = 0;
        args.System.Self(args.Mob, "vg-disease-spiky-off");
    }

    protected override void ResetCopy()
    {
        _skip = false;
        _bruteSubtracted = 0;
    }
}

/// <summary>
///     vg13 Wizarditis: grey hair and a dwarf beard, then wizard talk, then spells, then the robes.
/// </summary>
public sealed class VgEffectWizarditis : VgDiseaseEffect
{
    private static readonly Color Grey = Color.FromHex("#B2B2B2");
    private static readonly Color Brown = Color.FromHex("#663300");

    public override string Id => "wizarditis";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float BaseChance => 10;
    public override float MaxChance => 20;
    public override float MaxMultiplier => 4;

    private string? _oldHair;
    private string? _oldBeard;
    private Color? _oldHairColour;
    private Color? _oldBeardColour;
    private Color? _oldEyes;
    private bool _backedUp;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (Count == 0)
            system.Self(mob, "vg-disease-wizard-start");

        if (system.IsHuman(mob))
            Restyle(args);

        if (Count >= 10 && Count < 30)
        {
            if (system.Random.Prob(0.1f))
                system.Say(mob, Loc.GetString($"vg-disease-wizard-say-{system.Random.Next(1, 5)}"));
            if (system.Random.Prob(0.15f))
                system.Self(mob, $"vg-disease-wizard-feel-{system.Random.Next(1, 4)}");
        }
        else if (Count >= 30)
        {
            if (system.Random.Prob(0.2f))
                Cast(args);

            if (Count >= 60)
                WizardClothes(args);

            if (system.Random.Prob(0.05f))
                system.Self(mob, $"vg-disease-wizard-{(Count < 60 ? "magic" : "power")}-{system.Random.Next(1, 4)}");
        }
    }

    private void Restyle(VgEffectArgs args)
    {
        var mob = args.Mob;
        var genetics = args.EntMan.System<VgGeneticsSystem>();
        if (!_backedUp)
        {
            _oldHair = genetics.GetHairStyle(mob, HumanoidVisualLayers.Hair);
            _oldBeard = genetics.GetHairStyle(mob, HumanoidVisualLayers.FacialHair);
            _backedUp = true;
        }

        genetics.SetHairStyle(mob, HumanoidVisualLayers.Hair, "HumanHairOneshoulder");
        genetics.SetHairStyle(mob, HumanoidVisualLayers.FacialHair, "HumanFacialHairDwarf");
        var hair = genetics.SetHairColor(mob, HumanoidVisualLayers.Hair, Grey);
        var beard = genetics.SetHairColor(mob, HumanoidVisualLayers.FacialHair, Grey);
        var eyes = genetics.SetEyeColor(mob, Brown);
        _oldHairColour ??= hair;
        _oldBeardColour ??= beard;
        _oldEyes ??= eyes;
    }

    private void Cast(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var spells = new List<string> { "merlin", "darkside", "knock", "blind", "forcewall" };
        if (Multiplier >= 1.5f)
            spells.Add("emp");
        if (Multiplier >= 2)
            spells.Add("emagi");
        if (Multiplier >= 3)
            spells.Add("teleport");
        if (Multiplier >= 3.5f)
            spells.Add("disintegrate");

        var spell = system.Random.Pick(spells);
        system.Say(mob, Loc.GetString($"vg-disease-wizard-spell-{spell}"));
        var coords = args.EntMan.GetComponent<TransformComponent>(mob).Coordinates;
        switch (spell)
        {
            case "emp":
                args.EntMan.System<SharedEmpSystem>().EmpPulse(coords, 10, 50000, TimeSpan.FromSeconds(20), mob, predicted: false);
                break;
            case "knock":
                Knock(args, coords);
                break;
            case "blind":
                var status = args.EntMan.System<VgStatusSystem>();
                foreach (var target in system.InRange<MobStateComponent>(mob, 7))
                {
                    if (target.Owner == mob)
                        continue;
                    status.Blind(target, 20);
                    status.Blur(target, 20);
                }

                break;
            case "forcewall":
                args.EntMan.SpawnAtPosition("VgWizardForcefield", coords);
                break;
            case "teleport":
                Teleport(args);
                break;
            case "disintegrate":
                var victims = system.InRange<MobStateComponent>(mob, 1).Where(t => t.Owner != mob).ToList();
                if (victims.Count == 0)
                    break;
                var victim = system.Random.Pick(victims);
                if (!args.EntMan.HasComponent<PacifiedComponent>(mob))
                    args.EntMan.System<GibbingSystem>().Gib(victim);
                break;
            // "E'MAGI!" waits for vg13's arcane_act().
        }
    }

    /// <summary>
    ///     vg13 AULIE OXIN FIERA: doors, lockers and locks within 3 tiles unlock and open.
    /// </summary>
    private static void Knock(VgEffectArgs args, EntityCoordinates coords)
    {
        var lookup = args.EntMan.System<EntityLookupSystem>();
        var doors = args.EntMan.System<SharedDoorSystem>();
        var storage = args.EntMan.System<SharedEntityStorageSystem>();
        var locks = args.EntMan.System<LockSystem>();
        foreach (var uid in lookup.GetEntitiesInRange(coords, 3))
        {
            if (args.EntMan.TryGetComponent<DoorBoltComponent>(uid, out var bolt))
                doors.SetBoltsDown((uid, bolt), false);
            if (args.EntMan.TryGetComponent<LockComponent>(uid, out var lockComp))
                locks.Unlock(uid, null, lockComp);
            if (args.EntMan.HasComponent<DoorComponent>(uid))
                doors.TryOpen(uid);
            if (args.EntMan.HasComponent<EntityStorageComponent>(uid))
                storage.OpenStorage(uid);
        }
    }

    /// <summary>
    ///     vg13 SCYAR NILA: to a random clear floor tile on the host's grid.
    /// </summary>
    private static void Teleport(VgEffectArgs args)
    {
        var mob = args.Mob;
        var xform = args.EntMan.GetComponent<TransformComponent>(mob);
        if (xform.GridUid is not { } grid || !args.EntMan.TryGetComponent<MapGridComponent>(grid, out var gridComp))
            return;

        var maps = args.EntMan.System<SharedMapSystem>();
        var turf = args.EntMan.System<Content.Shared.Maps.TurfSystem>();
        var tiles = maps.GetAllTiles(grid, gridComp)
            .Where(t => !t.Tile.IsEmpty && !turf.IsTileBlocked(t, Content.Shared.Physics.CollisionGroup.Impassable))
            .ToList();
        if (tiles.Count == 0)
            return;

        var tile = args.System.Random.Pick(tiles);
        args.EntMan.System<SharedTransformSystem>().SetCoordinates(mob, maps.GridTileToLocal(grid, gridComp, tile.GridIndices));
    }

    private static void WizardClothes(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (system.IsHuman(mob))
        {
            if (system.Random.Prob(0.5f))
                system.ForceWear(mob, "head", "ClothingHeadHatWizardBlue", false, "ClothingHeadHatWizardBase");
            if (system.Random.Prob(0.5f))
                system.ForceWear(mob, "outerClothing", "ClothingOuterWizardBlue", false, "ClothingOuterWizardBase");
            if (system.Random.Prob(0.5f))
                system.ForceWear(mob, "shoes", "ClothingShoesSandalsBrown", false);
        }

        if (system.Random.Prob(0.5f))
            system.GiveItem(mob, "VgWizardStaff");
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (!args.System.IsHuman(args.Mob) || Count == 0 || !_backedUp)
            return;

        var genetics = args.EntMan.System<VgGeneticsSystem>();
        genetics.SetHairStyle(args.Mob, HumanoidVisualLayers.Hair, _oldHair);
        genetics.SetHairStyle(args.Mob, HumanoidVisualLayers.FacialHair, _oldBeard);
        if (_oldHairColour is { } hair)
            genetics.SetHairColor(args.Mob, HumanoidVisualLayers.Hair, hair);
        if (_oldBeardColour is { } beard)
            genetics.SetHairColor(args.Mob, HumanoidVisualLayers.FacialHair, beard);
        if (_oldEyes is { } eyes)
            genetics.SetEyeColor(args.Mob, eyes);
    }

    protected override void ResetCopy()
    {
        _oldHair = _oldBeard = null;
        _oldHairColour = _oldBeardColour = _oldEyes = null;
        _backedUp = false;
    }
}

/// <summary>
///     vg13 Magnitis: unless the host has iron in them, loose metal things within 3 tiles (6 and 9 as it goes on) are
///     pulled a step or more towards them.
/// </summary>
public sealed class VgEffectMagnitis : VgDiseaseEffect
{
    public override string Id => "magnitis";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float BaseChance => 5;
    public override float MaxChance => 20;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (system.ChemicalAmount(mob, "Iron") > 0)
            return;

        var intensity = 1 + (Count > 10 ? 1 : 0) + (Count > 20 ? 1 : 0);
        if (system.Random.Prob(0.2f))
            system.Self(mob, intensity < 3 ? "vg-disease-magnitis-slight" : "vg-disease-magnitis-powerful");

        var transforms = args.EntMan.System<SharedTransformSystem>();
        var turf = args.EntMan.System<Content.Shared.Maps.TurfSystem>();
        var origin = transforms.GetWorldPosition(mob);
        foreach (var metal in system.InRange<Content.Shared.Materials.PhysicalCompositionComponent>(mob, 3 * intensity))
        {
            if (metal.Owner == mob || !metal.Comp.MaterialComposition.ContainsKey("Steel"))
                continue;

            var xform = args.EntMan.GetComponent<TransformComponent>(metal);
            if (xform.Anchored || args.EntMan.System<Robust.Shared.Containers.SharedContainerSystem>().IsEntityInContainer(metal))
                continue;

            var steps = system.Random.Next(1, intensity + 1);
            for (var i = 0; i < steps; i++)
            {
                var pos = transforms.GetWorldPosition(xform);
                var delta = origin - pos;
                if (delta.LengthSquared() < 0.5f)
                    break;

                var step = new System.Numerics.Vector2(MathF.Sign(MathF.Round(delta.X)), MathF.Sign(MathF.Round(delta.Y)));
                var target = transforms.ToCoordinates(new MapCoordinates(pos + step, xform.MapID));
                if (turf.GetTileRef(target) is { } tile && turf.IsTileBlocked(tile, Content.Shared.Physics.CollisionGroup.Impassable))
                    break;
                transforms.SetWorldPosition((metal, xform), pos + step);
            }
        }
    }
}

/// <summary>
///     vg13 Retrotransposis: the host takes on the name, looks and genes of whoever first carried this strain.
/// </summary>
public sealed class VgEffectDnaSpread : VgDiseaseEffect
{
    public override string Id => "dnaspread";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;

    private bool _saved;
    private string _name = string.Empty;
    private List<int> _ui = new();
    private List<int> _se = new();
    private bool _activated;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (!_activated)
            args.System.Self(mob, "vg-disease-dnaspread");
        if (!args.EntMan.TryGetComponent<VgDnaComponent>(mob, out var dna))
            return;

        if (!_saved)
        {
            _name = dna.RealName;
            _ui = dna.UI.ToList();
            _se = dna.SE.ToList();
            _saved = true;
        }

        var genetics = args.EntMan.System<VgGeneticsSystem>();
        dna.UI.Clear();
        dna.UI.AddRange(_ui);
        dna.SE.Clear();
        dna.SE.AddRange(_se);
        dna.RealName = _name;
        args.EntMan.Dirty(mob, dna);
        genetics.UpdateAppearance((mob, dna));
        if (!string.IsNullOrEmpty(_name))
            args.EntMan.System<MetaDataSystem>().SetEntityName(mob, _name);
        genetics.DomutCheck((mob, dna));
        _activated = true;
    }

    public override void Deactivate(VgEffectArgs args) => _activated = false;

    // vg13 getcopy() keeps the first host's DNA.
    protected override void ResetCopy() => _activated = false;
}

/// <summary>
///     vg13's species symptoms (Kingston Syndrome, Vox Pox, Forced Humanity, Reptile Dysfunction, Kafkaesque Syndrome,
///     Grey Anatomy): the host's body becomes one of that species, keeping its DNA, name and damage.
/// </summary>
public abstract class VgSpeciesChangeEffect : VgDiseaseEffect
{
    protected abstract string Species { get; }

    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        if (!args.System.IsHuman(mob) || !args.EntMan.TryGetComponent<VgDnaComponent>(mob, out var dna) || dna.Species == Species)
            return;

        // Swapping bodies can't happen while the disease is being worked through.
        args.System.After(TimeSpan.Zero, mob, () =>
        {
            if (args.EntMan.System<VgGeneticsSystem>().ChangeSpecies((mob, dna), Species) is { } body)
                Changed(args, body);
        });
    }

    protected virtual void Changed(VgEffectArgs args, EntityUid body)
    {
    }
}

public sealed class VgEffectCatbeast : VgSpeciesChangeEffect
{
    public override string Id => "catbeast";
    protected override string Species => "Tajaran";
}

public sealed class VgEffectVox : VgSpeciesChangeEffect
{
    public override string Id => "vox";
    protected override string Species => "Vox";
}

public sealed class VgEffectHuman : VgSpeciesChangeEffect
{
    public override string Id => "human";
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    protected override string Species => "Human";
}

public sealed class VgEffectLizard : VgSpeciesChangeEffect
{
    public override string Id => "lizard";
    protected override string Species => "Reptilian";
}

public sealed class VgEffectInsectoid : VgSpeciesChangeEffect
{
    public override string Id => "insectoid";
    protected override string Species => "Insectoid";

    protected override void Changed(VgEffectArgs args, EntityUid body)
    {
        if (args.System.Random.Prob(0.05f))
            args.System.Say(body, Loc.GetString("vg-disease-insectoid-say"));
    }
}

public sealed class VgEffectGrey : VgSpeciesChangeEffect
{
    public override string Id => "grey";
    protected override string Species => "Grey";
}

/// <summary>
///     vg13 Monkism Syndrome: the monkey gene turns on.
/// </summary>
public sealed class VgEffectMonkey : VgDiseaseEffect
{
    public override string Id => "monkey";
    public override int Stage => 4;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.IsHuman(args.Mob))
            args.System.ActivateGeneBlock(args.Mob, "MONKEY");
    }
}
