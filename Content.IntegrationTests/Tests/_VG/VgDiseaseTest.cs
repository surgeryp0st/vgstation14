using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Disease;
using Content.Shared._VG.Body;
using Content.Shared._VG.Disease;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 disease2: strains, the immune system, progression and mutation.
/// </summary>
[TestFixture]
[TestOf(typeof(VgDiseaseSystem))]
public sealed class VgDiseaseTest
{
    private static readonly Dictionary<VgEffectDanger, float> Flavor = new() { [VgEffectDanger.Flavor] = 1 };

    private sealed class TestIncubator(Dictionary<string, float> reagents) : IVgIncubator
    {
        public bool Has(string reagent, float amount) => reagents.GetValueOrDefault(reagent) >= amount;

        public bool Remove(string reagent, float amount)
        {
            if (reagents.GetValueOrDefault(reagent) <= 0)
                return false;
            reagents[reagent] = System.Math.Max(0, reagents[reagent] - amount);
            return true;
        }
    }

    [Test]
    public async Task InfectionImmunityAndCure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid mob = default;
        string key = null!;
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var carrier = entMan.GetComponent<VgDiseaseCarrierComponent>(mob);
            Assert.That(carrier.Antibodies, Has.Count.EqualTo(VgAntigens.All.Length), "antibodies rolled at birth");

            var virus = VgDisease.OfForm(VgPathogenForm.Virus);
            diseases.MakeRandom(virus, (50, 50), (100, 100), null, Flavor);
            Assert.Multiple(() =>
            {
                Assert.That(virus.Effects, Has.Count.EqualTo(4), "one effect per stage");
                Assert.That(virus.Effects.Select(e => e.Stage), Is.EqualTo(new[] { 1, 2, 3, 4 }));
                Assert.That(virus.Spread & VgSpread.Blood, Is.EqualTo(VgSpread.Blood));
                Assert.That(virus.Antigens, Is.Not.Empty);
            });

            // Antibodies too weak to stop it: it gets in, a copy with its own stage and a weaker infection chance.
            foreach (var antigen in virus.Antigens)
                diseases.SetAntibody(mob, antigen, 0);
            virus.Stage = 3;
            Assert.That(diseases.Infect(mob, virus, forced: true));
            key = virus.Key;
            var carried = carrier.Diseases[key];
            Assert.Multiple(() =>
            {
                Assert.That(carried, Is.Not.SameAs(virus));
                Assert.That(carried.Stage, Is.EqualTo(2), "a virus drops a stage on spread");
                Assert.That(carried.InfectionChance, Is.EqualTo(virus.InfectionChance - 10));
                Assert.That(diseases.Infect(mob, virus, forced: true), Is.False, "already carried");
            });

            // Spaceacillin raises the antibodies to 50, then only rarely further.
            for (var i = 0; i < 200; i++)
            {
                var ev = new VgAntipathogenicEvent(50, new List<string>(), 1);
                entMan.EventBus.RaiseLocalEvent(mob, ref ev);
            }

            Assert.That(diseases.Antibody(mob, carried.Antigens[0]), Is.InRange(50, 65));
        });

        // Antibodies at the virus's strength drive it off at its next activation.
        await server.WaitRunTicks(pair.SecondsToTicks(4.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgDiseaseSystem>().HasDisease(mob, key), Is.False, "cured by antibodies");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ProgressionFeverAndOverload()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid mob = default;
        float before = 0;
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var virus = VgDisease.OfForm(VgPathogenForm.Parasite);
            virus.Spread = VgSpread.Blood;
            diseases.MakeRandom(virus, (100, 100), (100, 100), null, Flavor);
            virus.Effects.Clear();
            virus.Effects.Add(diseases.CreateEffect("invisible")!);
            virus.Stage = 4;
            foreach (var antigen in virus.Antigens)
                diseases.SetAntibody(mob, antigen, 60);
            Assert.That(diseases.Infect(mob, virus, forced: true));
            before = entMan.GetComponent<TemperatureComponent>(mob).Temperature;
        });

        await server.WaitRunTicks(pair.SecondsToTicks(4.5f));
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var carried = diseases.Diseases(mob).Values.Single();
            Assert.Multiple(() =>
            {
                Assert.That(carried.Ticks, Is.GreaterThan(0), "it progresses on the Life() tick");
                Assert.That(entMan.GetComponent<TemperatureComponent>(mob).Temperature, Is.GreaterThan(before),
                    "60 antibodies against a full-stage infection make a fever");
            });

            diseases.Overload((mob, entMan.GetComponent<VgDiseaseCarrierComponent>(mob)));
            Assert.Multiple(() =>
            {
                Assert.That(diseases.Diseases(mob), Is.Empty, "an overload wipes out every infection");
                Assert.That(diseases.IsOverloaded(mob));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Mutation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var diseases = server.EntMan.System<VgDiseaseSystem>();
            var virus = VgDisease.OfForm(VgPathogenForm.Virus);
            diseases.MakeRandom(virus, (50, 50), (50, 50), null, Flavor);

            // Mutagen alone: a new effect, and a new strain.
            var subId = virus.SubId;
            var effects = virus.Effects.ToList();
            var result = diseases.Incubate(virus, new TestIncubator(new() { [VgDiseaseSystem.Mutagen] = 1 }), 100);
            Assert.Multiple(() =>
            {
                Assert.That(result.Major);
                Assert.That(virus.Effects.Where((e, i) => e != effects[i]).Count(), Is.EqualTo(1));
            });

            // Creatine alone: stronger.
            result = diseases.Incubate(virus, new TestIncubator(new() { [VgDiseaseSystem.Creatine] = 1 }), 100);
            Assert.That(result.StrengthChange, Is.InRange(1, 5));
            Assert.That(virus.Strength, Is.EqualTo(50 + result.StrengthChange));

            // Mutagen and creatine: more robust.
            result = diseases.Incubate(virus,
                new TestIncubator(new() { [VgDiseaseSystem.Mutagen] = 1, [VgDiseaseSystem.Creatine] = 1 }), 100);
            Assert.That(virus.Robustness, Is.EqualTo(50 + result.RobustnessChange));
            Assert.That(result.RobustnessChange, Is.InRange(1, 5));

            // A mutation modifier of 0 forbids mutating.
            virus.MutationModifier = 0;
            result = diseases.Incubate(virus, new TestIncubator(new() { [VgDiseaseSystem.Mutagen] = 1 }), 100);
            Assert.That(result.Major, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     Every symptom, at its strongest, activates twice and deactivates on a human of its own without throwing.
    /// </summary>
    [Test]
    public async Task EveryEffectRuns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        var running = new List<(EntityUid Mob, VgDisease Disease, VgDiseaseEffect Effect)>();
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var effects = diseases.AllEffects().ToList();
            Assert.Multiple(() =>
            {
                for (var stage = 1; stage <= 4; stage++)
                    Assert.That(effects.Count(e => e.Stage == stage && !e.Restricted), Is.GreaterThan(10), $"stage {stage} symptoms");
            });

            var i = 0;
            foreach (var template in effects)
            {
                var mob = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(i % 10, i / 10)));
                i++;
                var virus = VgDisease.OfForm(VgPathogenForm.Virus);
                diseases.MakeRandom(virus, (50, 50), (50, 50), null, Flavor);
                var effect = diseases.CreateEffect(template.Id)!;
                effect.Multiplier = effect.MaxMultiplier;
                virus.Effects.Clear();
                virus.Effects.Add(effect);
                running.Add((mob, virus, effect));
                for (var n = 0; n < 2; n++)
                {
                    Assert.DoesNotThrow(() => effect.Activate(new VgEffectArgs(mob, virus, effect, diseases)), template.Id);
                    effect.Count++;
                }
            }
        });

        await server.WaitRunTicks(pair.SecondsToTicks(6));
        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            foreach (var (mob, virus, effect) in running)
            {
                if (entMan.Deleted(mob))
                    continue;
                Assert.DoesNotThrow(() => effect.Deactivate(new VgEffectArgs(mob, virus, effect, diseases)), effect.Id);
            }
        });

        await server.WaitRunTicks(5);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 contact spread: touching a carrier passes on a contact pathogen, unless sterile gloves are on the hand.
    /// </summary>
    [Test]
    public async Task ContactSpreadAndSterility()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var diseases = entMan.System<VgDiseaseSystem>();
            var carrier = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var bare = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var gloved = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var gloves = entMan.SpawnEntity("ClothingHandsGlovesLatex", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(gloved, gloves, "gloves", force: true));

            var virus = VgDisease.OfForm(VgPathogenForm.Virus);
            diseases.MakeRandom(virus, (50, 50), (50, 50), null, Flavor);
            virus.Spread = VgSpread.Contact;
            virus.InfectionChance = 100;
            foreach (var mob in new[] { carrier, bare, gloved })
            {
                foreach (var antigen in virus.Antigens)
                    diseases.SetAntibody(mob, antigen, 0);
            }

            Assert.That(diseases.Infect(carrier, virus, forced: true));
            diseases.Diseases(carrier)[virus.Key].InfectionChance = 100;

            var touch = new VgContactEvent(carrier, VgBodyParts.Hands, VgBodyParts.FullTorso);
            entMan.EventBus.RaiseLocalEvent(gloved, ref touch);
            touch = new VgContactEvent(carrier, VgBodyParts.Hands, VgBodyParts.FullTorso);
            entMan.EventBus.RaiseLocalEvent(bare, ref touch);
            Assert.Multiple(() =>
            {
                Assert.That(diseases.HasDisease(bare, virus.Key), "a bare hand catches it");
                Assert.That(diseases.HasDisease(gloved, virus.Key), Is.False, "latex gloves are sterile");
            });
        });

        await pair.CleanReturnAsync();
    }
}
