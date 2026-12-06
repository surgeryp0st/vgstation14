using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Speech.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease.Effects;

// vg13 code/modules/virus2/effect/stage_3.dm. Not here: Cattulism (needs vg13's see_in_dark), Colorful Syndrome (needs
// vg13's paint), Chimeral Xenosis (needs limbs of other species), and the restricted cyborg, MoMMI, xenomorph,
// wendigo and cult symptoms, which belong to the predefined diseases.

public sealed class VgEffectToxins : VgDiseaseEffect
{
    public override string Id => "toxins";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float MaxMultiplier => 3;

    public override void Activate(VgEffectArgs args)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Toxin"] = 2 * args.Multiplier;
        args.System.Damage(args.Mob, damage);
    }
}

public sealed class VgEffectShakey : VgDiseaseEffect
{
    public override string Id => "shakey";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxMultiplier => 3;

    public override void Activate(VgEffectArgs args) => args.System.ShakeCamera(args.Mob, (int) (5 * args.Multiplier));
}

public sealed class VgEffectTelepathic : VgDiseaseEffect
{
    public override string Id => "telepathic";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
    public override int MaxCount => 1;

    public override void Activate(VgEffectArgs args) => args.System.ActivateGeneBlock(args.Mob, "TELEPATHY");
}

public sealed class VgEffectMind : VgDiseaseEffect
{
    public override string Id => "mind";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.EntMan.TryGetComponent<VgBodyComponent>(args.Mob, out var body))
            return;

        var bodies = args.EntMan.System<SharedVgBodySystem>();
        if (!args.System.IsHuman(args.Mob))
        {
            bodies.AdjustBrainLoss((args.Mob, body), 50 - body.BrainLoss);
            return;
        }

        if (bodies.TryGetOrgan((args.Mob, body), "brain", out var brain) && brain.Damage < brain.MinBrokenDamage)
            bodies.TakeOrganDamage((args.Mob, body), brain, 5);
    }
}

public sealed class VgEffectHallucinations : VgDiseaseEffect
{
    public override string Id => "hallucinations";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args) => args.EntMan.System<VgStatusSystem>().AddHallucination(args.Mob, 25);
}

public sealed class VgEffectDrunk : VgDiseaseEffect
{
    public override string Id => "drunk";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float MaxMultiplier => 7;

    public VgEffectDrunk() => Multiplier = 3;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-drunk");
        if (args.System.ChemicalAmount(args.Mob, "glasgow") < args.Multiplier * 5)
            args.System.AddChemical(args.Mob, "glasgow", args.Multiplier * 5);
    }
}

public sealed class VgEffectGiggle : VgDiseaseEffect
{
    public override string Id => "giggle";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-emote-giggle");
}

public sealed class VgEffectChickenpox : VgDiseaseEffect
{
    private static readonly SoundSpecifier Splat = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");

    public override string Id => "chickenpox";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args)
    {
        var system = args.System;
        if (system.Random.Prob(0.3f))
            system.Say(args.Mob, system.Random.Pick(new[] { "BAWWWK!", "BAAAWWK!", "CLUCK!", "CLUUUCK!", "BAAAAWWWK!" }));

        if (!system.Random.Prob(0.15f))
            return;

        system.EmoteLine(args.Mob, "vg-disease-emote-egg");
        args.EntMan.System<SharedAudioSystem>().PlayPvs(Splat, args.Mob);
        var egg = system.IsSpecies(args.Mob, "Vox") ? "VgFoodEggVox" : "VgFoodEgg";
        args.EntMan.SpawnAtPosition(egg, args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
    }
}

public sealed class VgEffectConfusion : VgDiseaseEffect
{
    public override string Id => "confusion";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-confusion");
        args.EntMan.System<VgStatusSystem>().AddConfused(args.Mob, 10);
    }
}

public sealed class VgEffectMutation : VgDiseaseEffect
{
    public override string Id => "mutation";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Deadly;

    public override void Activate(VgEffectArgs args)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict["Clone"] = 2;
        args.System.Damage(args.Mob, damage);
    }
}

public sealed class VgEffectGroan : VgDiseaseEffect
{
    public override string Id => "groan";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-emote-groan");
}

public sealed class VgEffectSweat : VgDiseaseEffect
{
    public override string Id => "sweat";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    // vg13 wet(800, TURF_WET_WATER): a slippery water puddle.
    public override void Activate(VgEffectArgs args)
    {
        if (!args.System.Random.Prob(0.3f))
            return;

        args.System.EmoteLine(args.Mob, "vg-disease-emote-sweat");
        args.System.Spill(args.Mob, "Water", 10);
    }
}

/// <summary>
///     vg13 Elvisism: glued-on sunglasses, confusion, Elvis's lines and moves, and a pompadour with sideburns for
///     humans.
/// </summary>
public sealed class VgEffectElvis : VgDiseaseEffect
{
    private const string Glasses = "ClothingEyesGlassesSunglasses";

    public override string Id => "elvis";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (!system.IsHuman(mob))
            return;

        system.ForceWear(mob, "eyes", Glasses, glue: true);
        args.EntMan.System<VgStatusSystem>().AddConfused(mob, 10);

        if (system.Random.Prob(0.5f))
            system.Say(mob, Loc.GetString($"vg-disease-elvis-say-{system.Random.Next(1, 5)}"));
        else
            system.EmoteText(mob, Loc.GetString($"vg-disease-elvis-emote-{system.Random.Next(1, 4)}", ("mob", mob)));

        if (!system.IsSpecies(mob, "Human"))
            return;

        system.After(TimeSpan.FromSeconds(5), mob, () =>
        {
            var genetics = args.EntMan.System<VgGeneticsSystem>();
            if (genetics.GetHairStyle(mob, HumanoidVisualLayers.Hair) != "HumanHairPompadour")
                genetics.SetHairStyle(mob, HumanoidVisualLayers.Hair, "HumanHairPompadour");
            if (genetics.GetHairStyle(mob, HumanoidVisualLayers.FacialHair) != "HumanFacialHairElvis")
                genetics.SetHairStyle(mob, HumanoidVisualLayers.FacialHair, "HumanFacialHairElvis");
        });
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (args.System.Unglue(args.Mob, "eyes", Glasses) != null)
            args.EntMan.System<Content.Shared.Inventory.InventorySystem>().TryUnequip(args.Mob, "eyes", silent: true, force: true);
    }
}

/// <summary>
///     vg13 Pierrot's Throat: a glued-on clown mask, psilocybin and honking; stronger strains add clown shoes, the
///     suit and clumsiness.
/// </summary>
public sealed class VgEffectPierrotThroat : VgDiseaseEffect
{
    public override string Id => "pthroat";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;
    public override float MaxMultiplier => 4;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        system.ForceWear(mob, "mask", "ClothingMaskClown", glue: true);
        system.AddChemical(mob, "psilocybin", 20);
        system.Say(mob, system.Random.Pick(new[] { "HONK!", "Honk!", "Honk.", "Honk?", "Honk!!", "Honk?!", "Honk..." }));

        if (!system.IsHuman(mob))
            return;

        if (args.Multiplier >= 2)
            system.ForceWear(mob, "shoes", "ClothingShoesClown", glue: true);
        if (args.Multiplier >= 3)
            system.ForceWear(mob, "jumpsuit", "ClothingUniformJumpsuitClown", glue: true);
        if (args.Multiplier >= 3.5f)
            system.ActivateGeneBlock(mob, "CLUMSY");
    }
}

public sealed class VgEffectHorseThroat : VgDiseaseEffect
{
    public override string Id => "horsethroat";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Hindrance;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.EntMan.HasComponent<VgBodyComponent>(args.Mob))
            return;

        args.System.ForceWear(args.Mob, "mask", "VgClothingMaskHorseHeadMagic", glue: true);
        args.System.Self(args.Mob, "vg-disease-horse");
    }
}

/// <summary>
///     vg13 Pro-tagonista Syndrome: bright anime hair; stronger strains add a glued-on schoolgirl uniform, kneesocks,
///     cat ears (glued on when stronger still) with a "nya", and a toy or real katana.
/// </summary>
public sealed class VgEffectAnimeHair : VgDiseaseEffect
{
    private static readonly Color[] Colours =
    {
        Color.FromHex("#FF6699"), Color.FromHex("#FF0000"), Color.FromHex("#00FF00"), Color.FromHex("#0000FF"),
        Color.FromHex("#660066"),
    };

    public override string Id => "anime_hair";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override int MaxCount => 1;
    public override float MaxMultiplier => 4;

    private static readonly string[] Nyas = { " Nyaa", "  nya", "  Nyaa~", "~" };
    private readonly System.Random _rng = new();
    private bool _givenKatana;
    private Color? _oldColour;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (!system.IsHuman(mob))
            return;

        var old = args.EntMan.System<VgGeneticsSystem>().SetHairColor(mob, HumanoidVisualLayers.Hair, system.Random.Pick(Colours));
        _oldColour ??= old;

        var multiplier = args.Multiplier;
        if (multiplier >= 1.5f)
            system.ForceWear(mob, "jumpsuit", "VgClothingUniformSchoolgirl", glue: true);
        if (multiplier >= 1.8f)
            system.ForceWear(mob, "shoes", "VgClothingShoesKneesocks", glue: true);

        if (multiplier >= 2)
        {
            system.ForceWear(mob, "head", "ClothingHeadHatCatEars", glue: multiplier >= 2.3f);
            VoiceActive = true;
        }

        if (multiplier >= 2.5f && !_givenKatana)
        {
            system.GiveItem(mob, multiplier >= 3 ? "Katana" : "VgToyKatana");
            _givenKatana = true;
        }
    }

    public override void Deactivate(VgEffectArgs args)
    {
        var system = args.System;
        system.Self(args.Mob, "vg-disease-anime-off");
        system.Unglue(args.Mob, "shoes", "VgClothingShoesKneesocks");
        system.Unglue(args.Mob, "jumpsuit", "VgClothingUniformSchoolgirl");
        if (_oldColour is { } colour)
            args.EntMan.System<VgGeneticsSystem>().SetHairColor(args.Mob, HumanoidVisualLayers.Hair, colour);
    }

    public override string AffectVoice(string message)
    {
        return _rng.NextDouble() < 0.2
            ? message + Nyas[_rng.Next(Nyas.Length)]
            : message;
    }

    protected override void ResetCopy()
    {
        _givenKatana = false;
        _oldColour = null;
    }
}

/// <summary>
///     vg13 Self-lubricating Footstep Syndrome: glued-on slippy clown shoes that lube the floor (10% a step per
///     strength), and clumsiness above 1.5.
/// </summary>
public sealed class VgEffectLubeFoot : VgDiseaseEffect
{
    public override string Id => "lubefoot";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float MaxMultiplier => 9.5f;
    public override int MaxCount => 1;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (system.IsHuman(mob))
        {
            if (args.Multiplier > 1.5f && Count == 0)
            {
                system.Self(mob, "vg-disease-lubefoot-inept");
                system.ActivateGeneBlock(mob, "CLUMSY");
            }

            // Clown shoes may save you.
            if (system.ForceWear(mob, "shoes", "VgClothingShoesClownSlippy", glue: true, "ClothingShoesClown") is { } shoes &&
                args.EntMan.TryGetComponent<VgLubeShoesComponent>(shoes, out var lube))
            {
                lube.Chance = MathF.Max(lube.Chance, 10 * args.Multiplier);
            }
        }

        if (system.Random.Prob(0.15f))
            system.Self(mob, "vg-disease-lubefoot");
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (args.System.Unglue(args.Mob, "shoes", "VgClothingShoesClownSlippy") is not { } shoes)
            return;

        args.System.Self(args.Mob, "vg-disease-lubefoot-off");
        if (args.EntMan.TryGetComponent<VgLubeShoesComponent>(shoes, out var lube))
            lube.Chance = 0;
    }
}

/// <summary>
///     vg13 Epidermolysis Bullosa: touching or bumping into anyone tears 10 brute off one of the host's limbs.
/// </summary>
public sealed class VgEffectButterflySkin : VgDiseaseEffect
{
    public override string Id => "butterfly_skin";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override int MaxCount => 1;

    private bool _skip;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.HasNoSkin(args.Mob))
        {
            _skip = true;
            return;
        }

        args.System.Self(args.Mob, "vg-disease-butterfly-on");
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (!_skip)
            args.System.Self(args.Mob, "vg-disease-butterfly-off");
    }

    public override void OnTouch(VgEffectArgs args, EntityUid toucher, EntityUid touched, bool bump)
    {
        if (Count == 0 || _skip)
            return;

        var system = args.System;
        var mob = args.Mob;
        var limb = system.RandomOrganicLimb(mob);
        var limbName = limb == null ? "" : Loc.GetString($"vg-limb-{limb.Replace('_', '-')}");
        var suffix = limb == null ? "" : "-limb";

        if (toucher == mob)
        {
            system.Self(mob, $"vg-disease-butterfly-bump{suffix}", ("target", touched), ("limb", limbName));
        }
        else
        {
            var verb = bump ? "bump" : "touch";
            system.Self(mob, $"vg-disease-butterfly-{verb}-host{suffix}", ("toucher", toucher), ("limb", limbName));
            system.Self(toucher, $"vg-disease-butterfly-{verb}-other{suffix}", ("host", mob), ("limb", limbName));
        }

        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = 10;
        system.Damage(mob, limb == null ? damage : damage.WithVgZone(limb));
    }

    protected override void ResetCopy() => _skip = false;
}

public sealed class VgEffectThickBlood : VgDiseaseEffect
{
    public override string Id => "thick_blood";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    private bool _skip;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (_skip || args.EntMan.System<Content.Shared._VG.Species.VgSpeciesSystem>().Get(mob)?.NoBlood == true)
        {
            _skip = true;
            return;
        }

        if (system.ChemicalAmount(mob, "clotting_agent") >= 5)
            return;

        system.AddChemical(mob, "clotting_agent", 5);
        if (args.EntMan.TryGetComponent<VgBodyComponent>(mob, out var body) &&
            body.Limbs.Values.Any(l => (l.Status & VgLimbStatus.Bleeding) != 0))
        {
            system.Self(mob, "vg-disease-thick-blood");
        }
    }

    protected override void ResetCopy() => _skip = false;
}

public sealed class VgEffectTeratoma : VgDiseaseEffect
{
    private static readonly string[] Organs =
    {
        "VgOrganHeart", "VgOrganLungs", "VgOrganLiver", "VgOrganKidneys", "VgOrganBrain", "VgOrganAppendix",
        "VgOrganEyes",
    };

    public override string Id => "teratoma";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args)
    {
        var organ = args.EntMan.SpawnAtPosition(args.System.Random.Pick(Organs),
            args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
        args.System.VisibleWith(args.Mob, "vg-disease-teratoma", "vg-disease-teratoma-self", ("organ", organ));
    }
}

/// <summary>
///     vg13 Polymelia Syndrome: one more hand per whole point of strength, with a spray of blood. They fall off as
///     arms when it's cured.
/// </summary>
public sealed class VgEffectMultiArm : VgDiseaseEffect
{
    public override string Id => "multiarm";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
    public override float MaxMultiplier => 3;
    public override int MaxCount => 1;

    private readonly List<string> _hands = new();

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var amount = (int) MathF.Round(args.Multiplier);
        if (amount <= 0 || !args.EntMan.HasComponent<HandsComponent>(mob))
            return;

        var bled = args.EntMan.HasComponent<Content.Shared.Body.Components.BloodstreamComponent>(mob);
        if (bled)
            system.Drip(mob, system.Random.Next(4, 13));

        system.VisibleWith(mob, amount > 1 ? "vg-disease-multiarm-many" : "vg-disease-multiarm-one", "vg-disease-multiarm-self",
            ("count", amount), ("blood", bled ? "yes" : "no"));

        var hands = args.EntMan.System<SharedHandsSystem>();
        for (var i = 0; i < amount; i++)
        {
            var name = $"vg-disease-arm-{_hands.Count}";
            hands.AddHand(mob, name, _hands.Count % 2 == 0 ? HandLocation.Right : HandLocation.Left);
            _hands.Add(name);
        }
    }

    public override void Deactivate(VgEffectArgs args)
    {
        if (Count == 0 || _hands.Count == 0)
            return;

        var mob = args.Mob;
        args.System.VisibleWith(mob, "vg-disease-multiarm-off", "vg-disease-multiarm-off-self");
        var hands = args.EntMan.System<SharedHandsSystem>();
        var coords = args.EntMan.GetComponent<TransformComponent>(mob).Coordinates;
        foreach (var name in _hands)
        {
            hands.RemoveHand(mob, name);
            var right = args.System.Random.Prob(0.5f);
            args.EntMan.SpawnAtPosition(right ? "VgLimbRightArm" : "VgLimbLeftArm", coords);
            args.EntMan.SpawnAtPosition(right ? "VgLimbRightHand" : "VgLimbLeftHand", coords);
        }

        _hands.Clear();
    }

    protected override void ResetCopy() => _hands.Clear();
}

public sealed class VgEffectCleanSmoke : VgDiseaseEffect
{
    public override string Id => "cleansmoke";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    // vg13 adds 5 cleaner and 5 PAI smoke, a harmless puff of smoke.
    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-clean");
        args.System.AddChemical(args.Mob, "SpaceCleaner", 5);
        var smoke = args.EntMan.SpawnAtPosition("Smoke", args.EntMan.GetComponent<TransformComponent>(args.Mob).Coordinates);
        args.EntMan.System<SmokeSystem>().StartSmoke(smoke, new Solution(), 10, 5);
    }
}

public sealed class VgEffectDamageConverter : VgDiseaseEffect
{
    public override string Id => "damage_converter";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;
    public override float BaseChance => 10;
    public override float MaxChance => 50;
    public override float MaxMultiplier => 10;

    public VgEffectDamageConverter() => Multiplier = 5;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.EntMan.TryGetComponent<DamageableComponent>(args.Mob, out var damageable))
            return;

        var dict = args.EntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage((args.Mob, damageable)).DamageDict;
        if (dict.GetValueOrDefault("Brute") <= 0 && dict.GetValueOrDefault("Burn") <= 0)
            return;

        var amount = args.System.Random.Next(1, 4);
        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = -amount;
        damage.DamageDict["Burn"] = -amount;
        damage.DamageDict["Toxin"] = MathF.Max(1, amount * args.Multiplier / 5);
        args.System.Damage(args.Mob, damage);
    }
}

/// <summary>
///     vg13 Piratitis Syndrome: pirate speech. The teeth it knocks out wait for vg13's teeth.
/// </summary>
public sealed class VgEffectToothDecay : VgDiseaseEffect
{
    public override string Id => "toothdecay";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float MaxMultiplier => 3;

    private PirateAccentSystem? _pirate;

    public override void Activate(VgEffectArgs args)
    {
        _pirate = args.EntMan.System<PirateAccentSystem>();
        if (Count != 0)
            return;

        args.System.Self(args.Mob, args.System.Random.Prob(0.5f) ? "vg-disease-pirate-1" : "vg-disease-pirate-2");
        VoiceActive = true;
    }

    public override string AffectVoice(string message) => _pirate?.Accentuate(message) ?? message;
}

/// <summary>
///     vg13 Walker Syndrome: kicks something next to the host, 20% a tick per strength.
/// </summary>
public sealed class VgEffectWalker : VgDiseaseEffect
{
    public override string Id => "walker";
    public override int Stage => 3;
    public override VgEffectDanger Badness => VgEffectDanger.Harmful;
    public override float MaxMultiplier => 5;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        if (!system.Random.Prob(MathF.Min(1, 0.2f * args.Multiplier)) || !system.IsHuman(mob))
            return;

        var containers = args.EntMan.System<SharedContainerSystem>();
        var targets = system.Adjacent(mob).Where(e => !containers.IsEntityInContainer(e)).ToList();
        if (targets.Count == 0)
            return;

        var target = system.Random.Pick(targets);
        system.Face(mob, target);
        args.EntMan.System<VgCombatSystem>().KickAct(mob, target);
    }
}
