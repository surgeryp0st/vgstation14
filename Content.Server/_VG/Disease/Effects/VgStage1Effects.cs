using Robust.Shared.Prototypes;
using Content.Server._VG.Botany.Bees;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease.Effects;

// vg13 code/modules/virus2/effect/stage_1.dm. The cyborg, mommi, wendigo, xenomorph and cult warnings belong to the
// predefined diseases, which wait on their sources.

public sealed class VgEffectInvisible : VgDiseaseEffect
{
    public override string Id => "invisible";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
}

public sealed class VgEffectSneeze : VgDiseaseEffect
{
    public override string Id => "sneeze";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Emote(args.Mob, "Sneeze");
        // Infected mucus on the floor, half the time.
        if (args.System.Random.Prob(0.5f))
            args.System.Mucus(args.Mob);
    }
}

public sealed class VgEffectGunck : VgDiseaseEffect
{
    public override string Id => "gunck";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.Self(args.Mob, "vg-disease-gunck");
}

public sealed class VgEffectDrool : VgDiseaseEffect
{
    public override string Id => "drool";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-disease-emote-drool");
}

public sealed class VgEffectTwitch : VgDiseaseEffect
{
    public override string Id => "twitch";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-disease-emote-twitch");
}

public sealed class VgEffectHeadache : VgDiseaseEffect
{
    public override string Id => "headache";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.Self(args.Mob, "vg-disease-headache");
}

public sealed class VgEffectItching : VgDiseaseEffect
{
    public override string Id => "itching";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, args.System.HasNoSkin(args.Mob) ? "vg-disease-itching-bones" : "vg-disease-itching");
    }
}

public sealed class VgEffectDrained : VgDiseaseEffect
{
    public override string Id => "drained";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.Self(args.Mob, "vg-disease-drained");
}

public sealed class VgEffectEyewater : VgDiseaseEffect
{
    public override string Id => "eyewater";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.Self(args.Mob, "vg-disease-eyewater");
}

public sealed class VgEffectWheeze : VgDiseaseEffect
{
    public override string Id => "wheeze";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;

    public override void Activate(VgEffectArgs args) => args.System.EmoteLine(args.Mob, "vg-disease-emote-wheeze");
}

public sealed class VgEffectOptimistic : VgDiseaseEffect
{
    public override string Id => "optimistic";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;

    public override void Activate(VgEffectArgs args)
    {
        args.System.Self(args.Mob, "vg-disease-optimistic");
        if (args.System.ChemicalAmount(args.Mob, "tricordrazine") < 1)
            args.System.AddChemical(args.Mob, "tricordrazine", 1);
    }
}

public sealed class VgEffectSpyndrome : VgDiseaseEffect
{
    public override string Id => "spyndrome";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float MaxMultiplier => 4;

    public override void Activate(VgEffectArgs args)
    {
        if (args.System.ChemicalAmount(args.Mob, "gyro") < 3 * args.Multiplier)
            args.System.AddChemical(args.Mob, "gyro", 3 * args.Multiplier);
    }
}

public sealed class VgEffectBeeVomit : VgDiseaseEffect
{
    public override string Id => "bee_vomit";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float MaxMultiplier => 10;

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var multiplier = args.Multiplier;
        if (system.ChemicalAmount(mob, "honey") < 10 + multiplier * 2)
            system.AddChemical(mob, "honey", multiplier);

        if (!system.Random.Prob(Math.Clamp(0.04f * multiplier, 0, 1)))
            return;

        system.Self(mob, "vg-disease-bee-buzz");
        system.After(TimeSpan.FromSeconds(5), mob, () =>
        {
            if (system.Random.Prob(0.5f))
            {
                system.Emote(mob, "Cough");
                system.Visible(mob, "vg-disease-bee-cough", "vg-disease-bee-cough-self");
            }

            var bees = system.Entities.System<VgBeeSystem>();
            var swarm = bees.SpawnSwarm(system.Entities.GetComponent<TransformComponent>(mob).Coordinates);
            var angry = false;
            for (var i = 0; i <= (int) multiplier; i++)
            {
                // vg13: 100 bees, 10 queens, 5 angry bees, 1 angry swarm, 1 hornet.
                var roll = system.Random.Next(117);
                ProtoId<Content.Shared._VG.Botany.Bees.VgBeeSpeciesPrototype> species = roll == 116 ? "VgBeesHornet" : "VgBees";
                var bee = VgBee.Make(species, roll is >= 100 and < 110);
                bee.Wild = true;
                angry |= roll is >= 110 and < 116;
                bees.AddBee(swarm, bee, update: false);
            }

            bees.UpdateDamage(swarm);
            bees.UpdateIcon(swarm);
            if (angry)
                bees.PanicAttack(swarm, null);
        });
    }
}

public sealed class VgEffectRadresist : VgDiseaseEffect
{
    public override string Id => "radresist";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Helpful;
    public override float BaseChance => 10;
    public override float MaxChance => 40;
    public override float MaxMultiplier => 5;

    public override void Activate(VgEffectArgs args)
    {
        if (!args.EntMan.TryGetComponent<VgRadiationComponent>(args.Mob, out var rad) || rad.Radiation <= 0)
            return;
        if (args.System.ChemicalAmount(args.Mob, "Hyronalin") >= 15)
            return;

        args.System.AddChemical(args.Mob, "Hyronalin", args.Multiplier);
        args.System.Self(args.Mob, "vg-disease-radresist");
    }
}

public sealed class VgEffectSoreness : VgDiseaseEffect
{
    public override string Id => "soreness";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;
    public override float BaseChance => 5;
    public override float MaxChance => 60;

    public override void Activate(VgEffectArgs args) => args.System.Self(args.Mob, "vg-disease-soreness");
}

public sealed class VgEffectSocialConfusion : VgDiseaseEffect
{
    public override string Id => "socialconfusion";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Flavor;
    public override float BaseChance => 5;
    public override float MaxChance => 25;

    public override void Activate(VgEffectArgs args)
    {
        var mobState = args.EntMan.System<MobStateSystem>();
        if (mobState.IsIncapacitated(args.Mob))
            return;

        if (args.System.NearestConsciousMob(args.Mob) is not { } other)
            return;

        var name = args.EntMan.GetComponent<MetaDataComponent>(other).EntityName.Split(' ')[0];
        var line = args.System.Random.Next(1, 21);
        args.System.Say(args.Mob, Loc.GetString($"vg-disease-greeting-{line}", ("name", name)));
    }
}

public sealed class VgEffectMilkFlourVomit : VgDiseaseEffect
{
    public override string Id => "milkflourvomit";
    public override int Stage => 1;
    public override VgEffectDanger Badness => VgEffectDanger.Annoying;
    public override float MaxMultiplier => 6;

    public VgEffectMilkFlourVomit()
    {
        Multiplier = 2;
    }

    public override void Activate(VgEffectArgs args)
    {
        var mob = args.Mob;
        var system = args.System;
        var multiplier = args.Multiplier;
        if (!system.IsHuman(mob) || !system.Random.Prob(0.33f))
            return;

        if (system.Random.Prob(0.5f))
        {
            system.Self(mob, "vg-disease-milk");
            system.After(TimeSpan.FromSeconds(1), mob, () =>
            {
                system.AddChemical(mob, "milk", multiplier * 10);
                system.Vomit(mob);
            });
        }
        else
        {
            system.Self(mob, "vg-disease-flour");
            system.Emote(mob, "Cough");
            var oxy = new DamageSpecifier();
            oxy.DamageDict["Oxygen"] = 2 * multiplier;
            system.Damage(mob, oxy);
            system.After(TimeSpan.FromSeconds(1), mob, () =>
            {
                system.AddChemical(mob, "Flour", multiplier * 10);
                system.Vomit(mob);
            });
        }
    }
}
