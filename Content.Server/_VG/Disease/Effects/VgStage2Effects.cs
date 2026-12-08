using System.Linq;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Genetics;
using Content.Shared._VG.Body;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease.Effects;

// vg13 code/modules/virus2/effect/stage_2.dm. Oleum, Dysplasia, Mega Laryngitis, Gastrointestinal Inflammation and
// the cult's Hemoptysis belong to the predefined diseases.

public sealed class VgEffectScream : VgDiseaseEffect
{
    public override string Id => "scream";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args) => args.System.Emote(args.Mob, "Scream");
}

public sealed class VgEffectDrowsness : VgDiseaseEffect
{
    public override string Id => "drowsness";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxMultiplier => 10;

    public VgEffectDrowsness() => Multiplier = 5;

    public override void Activate(VgEffectArgs args)
    {
        args.EntMan.System<VgStatusSystem>().AdjustDrowsiness(args.Mob, (int) args.Multiplier);
    }
}

public sealed class VgEffectSleepy : VgDiseaseEffect
{
    public override string Id => "sleepy";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    // vg13 emote("collapse"): Paralyse(2) and "collapses!".
    public override void Activate(VgEffectArgs args)
    {
        args.EntMan.System<VgStatusSystem>().Paralyse(args.Mob, 2);
        args.System.EmoteLine(args.Mob, "vg-disease-emote-collapse");
    }
}

public sealed class VgEffectBlind : VgDiseaseEffect
{
    public override string Id => "blind";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxChance => 8;
    public override float MaxMultiplier => 20;

    public VgEffectBlind() => Multiplier = 10;

    public override void Activate(VgEffectArgs args)
    {
        args.EntMan.System<VgStatusSystem>().Blind(args.Mob, args.Multiplier);
    }
}

/// <summary>
///     vg13 Anima Syndrome: coughing out clouds of every pathogen carried, airborne or not, unless something over the
///     mouth stops it.
/// </summary>
public sealed class VgEffectCough : VgDiseaseEffect
{
    public override string Id => "cough";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float MaxChance => 10;

    public override void Activate(VgEffectArgs args) => args.System.AnimaCough(args.Mob);
}

public sealed class VgEffectHungry : VgDiseaseEffect
{
    public override string Id => "hungry";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float MaxMultiplier => 20;

    public VgEffectHungry() => Multiplier = 10;

    public override void Activate(VgEffectArgs args)
    {
        var nutrition = args.EntMan.System<VgNutritionSystem>();
        var current = nutrition.GetNutrition(args.Mob);
        nutrition.AddNutrition(args.Mob, -Math.Min(current, 20 * args.Multiplier));
    }
}

public sealed class VgEffectFridge : VgDiseaseEffect
{
    public override string Id => "fridge";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-disease-emote-shiver");
}

public sealed class VgEffectHair : VgDiseaseEffect
{
    public const string Balding = "HumanHairBalding";

    public override string Id => "hair";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;
    public override float MaxMultiplier => 5;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.IsSpecies(args.Mob, "Human"))
            return;

        var genetics = args.EntMan.System<VgGeneticsSystem>();
        var style = genetics.GetHairStyle(args.Mob, HumanoidVisualLayers.Hair);
        if (style == null)
            return;

        var roll = args.System.Random.Prob(Math.Clamp(args.Multiplier * 0.2f, 0, 1));
        if (style != Balding)
        {
            args.System.Self(args.Mob, "vg-disease-hair-falling");
            if (roll)
                genetics.SetHairStyle(args.Mob, HumanoidVisualLayers.Hair, Balding);
        }
        else
        {
            args.System.Self(args.Mob, "vg-disease-hair-almost");
            if (roll)
                genetics.SetHairStyle(args.Mob, HumanoidVisualLayers.Hair, null);
        }
    }
}

public sealed class VgEffectStimulant : VgDiseaseEffect
{
    public override string Id => "stimulant";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-stimulant");
        if (args.System.ChemicalAmount(args.Mob, "hyperzine") < 10)
            args.System.AddChemical(args.Mob, "hyperzine", 4);
        if (args.System.Random.Prob(0.3f))
            args.EntMan.System<VgStatusSystem>().Jitter(args.Mob, 10);
    }
}

public sealed class VgEffectGaben : VgDiseaseEffect
{
    public override string Id => "gaben";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-gaben");
        if (!args.System.Random.Prob(0.1f))
            return;

        args.System.AddChemical(args.Mob, "Nutriment", 1000);
        if (args.EntMan.TryGetComponent<VgNutritionComponent>(args.Mob, out var nutrition))
            nutrition.OverEatDuration = 1000;
    }
}

public sealed class VgEffectBeard : VgDiseaseEffect
{
    public override string Id => "beard";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;
    public override float MaxMultiplier => 5;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.IsSpecies(args.Mob, "Human"))
            return;

        var mob = args.Mob;
        var system = args.System;
        var multiplier = args.Multiplier;
        system.After(TimeSpan.FromSeconds(5), mob, () =>
        {
            var beard = multiplier switch
            {
                >= 4 => "HumanFacialHairDwarf",
                >= 3 => "HumanFacialHairWise",
                >= 2 => "HumanFacialHairLongbeard",
                _ => "HumanFacialHairFullbeard",
            };

            var genetics = system.Entities.System<VgGeneticsSystem>();
            if (genetics.GetHairStyle(mob, HumanoidVisualLayers.FacialHair) == beard)
                return;

            genetics.SetHairStyle(mob, HumanoidVisualLayers.FacialHair, beard);
            system.Self(mob, "vg-disease-beard");
        });
    }
}

public sealed class VgEffectBloodyNose : VgDiseaseEffect
{
    public override string Id => "bloodynose";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.Random.Prob(0.3f))
            return;

        if (args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body) && !body.HasBlood)
            return;
        args.System.Drip(args.Mob);
    }
}

public sealed class VgEffectViralSputum : VgDiseaseEffect
{
    public override string Id => "viralsputum";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.Random.Prob(0.3f))
            return;

        args.System.Emote(args.Mob, "Cough");
        args.System.MessInfected(args.Mob, "VgViralSputum");
    }
}

public sealed class VgEffectLantern : VgDiseaseEffect
{
    public override string Id => "lantern";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
    public override float MaxMultiplier => 10;

    private bool _uncolored;
    private bool _told;

    public VgEffectLantern() => Multiplier = 4;

    public override void Activate(VgEffectArgs args)
    {
        // Space cleaner in the body when it goes off makes it white for good.
        if (args.System.ChemicalAmount(args.Mob, "SpaceCleaner") > 0)
            _uncolored = true;

        var colour = _uncolored ? Color.White : args.System.ChemicalColor(args.Mob) ?? Color.White;
        if (!_told)
        {
            args.System.Self(args.Mob, "vg-disease-lantern-on");
            _told = true;
        }

        var lights = args.EntMan.System<SharedPointLightSystem>();
        var light = lights.EnsureLight(args.Mob);
        lights.SetRadius(args.Mob, args.Multiplier, light);
        lights.SetEnergy(args.Mob, args.Multiplier / 3, light);
        lights.SetColor(args.Mob, colour, light);
        lights.SetEnabled(args.Mob, true, light);
    }

    public override void Deactivate(VgEffectArgs args)
    {
        args.EntMan.System<SharedPointLightSystem>().RemoveLightDeferred(args.Mob);
        args.System.Self(args.Mob, "vg-disease-lantern-off");
        _told = false;
    }

    protected override void ResetCopy()
    {
        _uncolored = false;
        _told = false;
    }
}

public sealed class VgEffectHangman : VgDiseaseEffect
{
    public override string Id => "hangman";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-hangman");
        VoiceActive = true;
    }

    public override string AffectVoice(string message)
    {
        var chars = message.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if ("aeiouAEIOU".Contains(chars[i]))
                chars[i] = '_';
        }

        return new string(chars);
    }
}

/// <summary>
///     vg13 Vitreous resonance: glass containers in hand shatter, and the hand either heals or burns.
/// </summary>
public sealed class VgEffectVitreous : VgDiseaseEffect
{
    private static readonly string[] Glass = { "BaseBeaker", "BaseSyringe", "BaseChemistryEmptyBottle" };
    private static readonly SoundSpecifier Shatter = new SoundCollectionSpecifier("GlassBreak");

    public override string Id => "vitreous";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float BaseChance => 25;
    public override float MaxChance => 75;
    public override float MaxMultiplier => 2;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var hands = args.EntMan.System<SharedHandsSystem>();
        var held = hands.EnumerateHands(mob).ToList();
        if (held.Count == 0 || !args.EntMan.HasComponent<VgBodyComponent>(mob))
            return;

        var hand = system.Random.Pick(held);
        if (!hands.TryGetHand(mob, hand, out var handData))
            return;
        var limb = handData.Value.Location == Content.Shared.Hands.Components.HandLocation.Left ? VgLimbs.LeftHand : VgLimbs.RightHand;
        var limbName = Loc.GetString($"vg-limb-{limb.Replace('_', '-')}");
        if (hands.GetHeldItem(mob, hand) is not { } item || !system.IsA(item, Glass))
        {
            if (system.Random.Prob(0.01f))
                system.Self(mob, "vg-disease-vitreous-aches", ("hand", limbName));
            return;
        }

        system.Self(mob, "vg-disease-vitreous-shatter", ("hand", limbName), ("item", item));
        system.SpillAll(item);
        args.EntMan.System<SharedAudioSystem>().PlayPvs(Shatter, mob, AudioParams.Default.WithVolume(-6));
        args.EntMan.QueueDeleteEntity(item);

        var multiplier = args.Multiplier;
        system.After(TimeSpan.FromSeconds(1), mob, () =>
        {
            if (system.Random.Prob(Math.Clamp(0.5f * multiplier, 0, 1)))
            {
                system.Self(mob, "vg-disease-vitreous-heal", ("hand", limbName));
                system.HealLimb(mob, limb);
            }
            else
            {
                system.Self(mob, "vg-disease-vitreous-burn", ("hand", limbName));
                var burn = new DamageSpecifier();
                burn.DamageDict["Burn"] = 15 * multiplier;
                system.Damage(mob, burn.WithVgZone(limb));
            }
        });
    }
}

/// <summary>
///     vg13 word-swapping voices (Opposite, Porcus Latinus): whole words from a list swap both ways, keeping a last
///     punctuation mark.
/// </summary>
public abstract class VgWordSwapEffect : VgDiseaseEffect
{
    protected abstract (string, string)[] Words { get; }

    public override string AffectVoice(string message)
    {
        var words = message.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            var punct = "";
            if (word.Length > 0 && ",.!?~".Contains(word[^1]))
            {
                punct = word[^1].ToString();
                word = word[..^1];
            }

            foreach (var (a, b) in Words)
            {
                if (string.Equals(word, a, StringComparison.OrdinalIgnoreCase))
                {
                    words[i] = b + punct;
                    break;
                }

                if (string.Equals(word, b, StringComparison.OrdinalIgnoreCase))
                {
                    words[i] = a + punct;
                    break;
                }
            }
        }

        return string.Join(' ', words);
    }
}

public sealed class VgEffectOpposite : VgWordSwapEffect
{
    public override string Id => "opposite";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;
    protected override (string, string)[] Words => VgDiseaseWordLists.Opposite;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-opposite-on");
        VoiceActive = true;
    }

    public override void Deactivate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-opposite-off");
        VoiceActive = false;
    }
}

public sealed class VgEffectPigLatin : VgWordSwapEffect
{
    public override string Id => "piglatin";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;
    protected override (string, string)[] Words => VgDiseaseWordLists.PigLatin;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-piglatin-on");
        VoiceActive = true;
    }

    // vg13 defines piglatin's deactivate() on /opposite by mistake, so it never says anything; it does stop.
    public override void Deactivate(VgEffectArgs args)
    {
        VoiceActive = false;
    }
}

/// <summary>
///     vg13 Porokeratosis Acanthus: keratin spines that dig into whoever bumps or touches the host (or whom it bumps).
/// </summary>
public sealed class VgEffectSpikySkin : VgDiseaseEffect
{
    public override string Id => "spiky_skin";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;
    public override float MaxMultiplier => 8;

    private bool _skip;

    public VgEffectSpikySkin() => Multiplier = 4;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.HasNoSkin(args.Mob))
        {
            _skip = true;
            return;
        }

        args.System.Self(args.Mob, "vg-disease-spiky-on");
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (!_skip)
            args.System.Self(args.Mob, "vg-disease-spiky-off");
    }

    public override void OnTouch(VgEffectArgs args, EntityUid toucher, EntityUid touched, bool bump)
    {
        if (Count == 0 || _skip)
            return;

        var system = args.System;
        var mob = args.Mob;
        var other = toucher == mob ? touched : toucher;
        var limb = system.RandomOrganicLimb(other);
        var limbName = limb == null ? null : Loc.GetString($"vg-limb-{limb.Replace('_', '-')}");

        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = args.Multiplier;
        if (limb != null)
            damage = damage.WithVgZone(limb);

        if (toucher == mob)
        {
            system.Self(mob, limbName == null ? "vg-disease-spiky-bump" : "vg-disease-spiky-bump-limb",
                ("target", touched), ("limb", limbName ?? ""));
        }
        else
        {
            var verb = bump ? "bump" : "touch";
            system.Self(mob, limbName == null ? $"vg-disease-spiky-{verb}-host" : $"vg-disease-spiky-{verb}-host-limb",
                ("toucher", toucher), ("limb", limbName ?? ""));
            system.Self(toucher, limbName == null ? $"vg-disease-spiky-{verb}-other" : $"vg-disease-spiky-{verb}-other-limb",
                ("host", mob), ("limb", limbName ?? ""));
        }

        system.Damage(other, damage);
    }

    protected override void ResetCopy() => _skip = false;
}

public sealed class VgEffectVegan : VgDiseaseEffect
{
    public override string Id => "vegan";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;

    public override void Activate(VgEffectArgs args) => args.System.ActivateGeneBlock(args.Mob, "VEGAN");
}

/// <summary>
///     vg13 Faminous Potation: plants nearby wither, produce rots, and plant people take clone damage.
/// </summary>
public sealed class VgEffectFamine : VgDiseaseEffect
{
    public override string Id => "famine";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxMultiplier => 3;

    public override void Activate(VgEffectArgs args)
    {
        var system = args.System;
        var mob = args.Mob;
        var multiplier = args.Multiplier;
        if (system.IsPlantPerson(mob))
        {
            var clone = new DamageSpecifier();
            clone.DamageDict["Clone"] = 5 * multiplier;
            system.Damage(mob, clone);
        }

        var trays = args.EntMan.System<VgHydroTraySystem>();
        foreach (var tray in system.InRange<VgHydroTrayComponent>(mob, 3 * multiplier))
        {
            switch (system.Random.Next(1, 4))
            {
                case 1:
                    trays.AddWater(tray, -system.Random.Next(1, 11));
                    trays.AddNutrient(tray, -system.Random.Next(1, 6));
                    break;
                case 2:
                    trays.AddToxins(tray, system.Random.Next(1, 51));
                    break;
                default:
                    tray.Comp.WeedCoefficient += 10; // WEEDLEVEL_MAX / 10
                    trays.AddWeeds(tray, 10);
                    trays.AddPests(tray, 10);
                    if (system.Random.Prob(0.05f))
                        trays.Die(tray);
                    break;
            }
        }

        foreach (var grown in system.InRange<VgGrownComponent>(mob, 2 * multiplier))
        {
            system.Visible(grown, "vg-disease-famine-rot");
            args.EntMan.SpawnAtPosition("FoodBadRecipe", args.EntMan.GetComponent<TransformComponent>(grown).Coordinates);
            args.EntMan.QueueDeleteEntity(grown);
            if (system.Random.Prob(Math.Clamp(0.3f / multiplier, 0, 1)))
                break;
        }
    }
}

public sealed class VgEffectCalorieBurn : VgDiseaseEffect
{
    public override string Id => "calorieburn";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;
    public override float MaxMultiplier => 4;

    public VgEffectCalorieBurn() => Multiplier = 1.5f;

    public override void Activate(VgEffectArgs args)
    {
        if (args.EntMan.TryGetComponent<VgNutritionComponent>(args.Mob, out var nutrition) && args.System.IsHuman(args.Mob))
            nutrition.CalorieBurnRate *= Multiplier;
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (args.EntMan.TryGetComponent<VgNutritionComponent>(args.Mob, out var nutrition) && args.System.IsHuman(args.Mob))
            nutrition.CalorieBurnRate /= Multiplier;
    }
}

public sealed class VgEffectCalorieConserve : VgDiseaseEffect
{
    public override string Id => "calorieconserve";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override int MaxCount => 1;
    public override float MaxMultiplier => 4;

    public VgEffectCalorieConserve() => Multiplier = 1.5f;

    public override void Activate(VgEffectArgs args)
    {
        if (args.EntMan.TryGetComponent<VgNutritionComponent>(args.Mob, out var nutrition) && args.System.IsHuman(args.Mob))
            nutrition.CalorieBurnRate /= Multiplier;
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (args.EntMan.TryGetComponent<VgNutritionComponent>(args.Mob, out var nutrition) && args.System.IsHuman(args.Mob))
            nutrition.CalorieBurnRate *= Multiplier;
    }
}

public sealed class VgEffectYelling : VgDiseaseEffect
{
    public override string Id => "yelling";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override int MaxCount => 1;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-yelling");
        VoiceActive = true;
    }

    public override string AffectVoice(string message) => (message + "!").ToUpperInvariant();
}

public sealed class VgEffectAntitox : VgDiseaseEffect
{
    public override string Id => "antitox";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-antitox");
        if (args.System.ChemicalAmount(args.Mob, "anti_toxin") < 1)
            args.System.AddChemical(args.Mob, "anti_toxin", 1);
    }
}

public sealed class VgEffectLimeDisease : VgDiseaseEffect
{
    private static readonly SoundSpecifier Splat = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");

    public override string Id => "limedisease";
    public override int Stage => 2;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args)
    {
        var system = args.System;
        if (system.Random.Prob(0.3f))
            system.Say(args.Mob, Loc.GetString(system.Random.Prob(0.5f) ? "vg-disease-lime-say-1" : "vg-disease-lime-say-2"));

        if (!system.Random.Prob(0.15f))
            return;

        system.EmoteLine(args.Mob, "vg-disease-emote-lime");
        args.EntMan.System<SharedAudioSystem>().PlayPvs(Splat, args.Mob);
        args.EntMan.SpawnAtPosition("FoodLime", args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
    }
}
