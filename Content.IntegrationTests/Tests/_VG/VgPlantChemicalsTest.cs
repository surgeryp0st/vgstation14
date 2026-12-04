using System.Linq;
using System.Collections.Generic;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Body;
using Content.Shared._VG.Life;
using Content.Server._VG.Chemistry;
using Content.Shared.Botany.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's plant-specific reagents (reagents_plant.dm): subtypes of other reagents that behave as their parent,
///     the recipes that take them in place of their parent (vg13 SACIDS, TOXINS, ...), and hemoscyanine.
/// </summary>
[TestFixture]
public sealed class VgPlantChemicalsTest
{
    private static readonly (string Id, string Parent)[] Subtypes =
    {
        ("kathalai", "dermaline"), ("mescaline", "SpaceDrugs"), ("cytisine", "synaptizine"),
        ("zeaxanthin", "imidazoline"), ("valerenic_acid", "stoxin"), ("formic_acid", "SulfuricAcid"),
        ("phenol", "PolytrinicAcid"), ("curare", "Neurotoxin"), ("solanine", "Toxin"),
        ("physostigmine", "Cryptobiolin"), ("hyoscyamine", "Impedrezene"), ("coriamyrtin", "lexorin"),
        ("thymol", "dexalin"), ("phytocarisol", "synthocarisol"), ("defalexorin", "HeartbreakerToxin"),
        ("phytosine", "alkycosine"), ("dandelion_dye", "Nutriment"),
    };

    private static EntityUid Dosed(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates coords, string reagent, float amount)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(amount)));
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(human, ref ev);
        return human;
    }

    [Test]
    public async Task SubtypesBehaveAsTheirParent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var (id, parent) in Subtypes)
                {
                    var reagent = proto.Index<ReagentPrototype>(id);
                    if (proto.TryIndex<ReagentPrototype>(parent, out var parentReagent))
                        Assert.That(reagent.LocalizedName, Is.Not.EqualTo(parentReagent.LocalizedName), id);

                    var vg = proto.Index<VgReagentPrototype>(id);
                    var vgParent = proto.Index<VgReagentPrototype>(parent);
                    Assert.That(vg.Metabolism, Is.EqualTo(vgParent.Metabolism), id);
                    Assert.That(vg.OverdoseAmount, Is.EqualTo(vgParent.OverdoseAmount), id);
                    Assert.That(vg.NutrimentFactor, Is.EqualTo(vgParent.NutrimentFactor), id);
                    Assert.That(vg.Effects.Count, Is.EqualTo(vgParent.Effects.Count), id);
                    Assert.That(vg.OverdoseEffects.Count, Is.EqualTo(vgParent.OverdoseEffects.Count), id);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SolaninePoisonsLikeToxin()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            float Toxin(EntityUid uid) =>
                entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault("Toxin").Float();

            var solanine = Dosed(entMan, map.GridCoords, "solanine", 10);
            var toxin = Dosed(entMan, map.GridCoords, "Toxin", 10);
            Assert.That(Toxin(solanine), Is.GreaterThan(0));
            Assert.That(Toxin(solanine), Is.EqualTo(Toxin(toxin)).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HemoscyanineDrainsBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var bloodstream = entMan.System<BloodstreamSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Blood(EntityUid human)
            {
                var comp = entMan.GetComponent<Content.Shared.Body.Components.BloodstreamComponent>(human);
                Assert.That(solutions.ResolveSolution(human, comp.BloodSolutionName, ref comp.BloodSolution, out var blood));
                return blood!.GetTotalPrototypeQuantity("Blood").Float();
            }

            float Lost(string reagent)
            {
                var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(human);
                bloodstream.TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(10)));
                var before = Blood(human);
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
                return before - Blood(human);
            }

            // 2 of vg13's 560 units a tick, scaled onto the bloodstream's maximum (600 x 1.2), less the 0.1 the body
            // makes back in the same tick now that it is below the reference volume.
            var lost = Lost("hemoscyanine") - Lost("Water");
            Assert.That(lost, Is.EqualTo(1.9f * 720f / 560f).Within(0.02f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecipesTakeThePlantChemicals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Mix(string product, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mix("hemoscyanine", ("solanine", 3), ("hyoscyamine", 3), ("phenol", 3)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("suxameth", ("solanine", 2), ("Chlorine", 2)), Is.EqualTo(4).Within(0.01));
                Assert.That(Mix("cryoxadone", ("thymol", 3), ("Water", 3), ("Oxygen", 3)), Is.GreaterThan(0));
                Assert.That(Mix("glycerol", ("Cornoil", 3), ("formic_acid", 1)), Is.GreaterThan(0));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     SS14's plants grow their vg13 counterparts' chemicals (seeds.dm), from Tools/_VG/botany/gen_plant_chemicals.py.
    /// </summary>
    [Test]
    public async Task PlantsGrowVg13Chemicals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            List<string> Chems(string plant)
            {
                Assert.That(proto.Index<EntityPrototype>(plant).TryGetComponent<PlantChemicalsComponent>(out var chems, factory), plant);
                return chems!.Chemicals.Keys.Select(k => k.Id).ToList();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Chems("CarrotPlants"), Is.EquivalentTo(new[] { "Nutriment", "zeaxanthin" }));
                Assert.That(Chems("NettlePlants"), Is.EquivalentTo(new[] { "Nutriment", "formic_acid" }));
                Assert.That(Chems("DeathNettlePlants"), Is.EquivalentTo(new[] { "Nutriment", "phenol" }));
                Assert.That(Chems("AmbrosiaDeusPlants"), Is.EquivalentTo(new[] { "Nutriment", "phytocarisol", "kathalai", "cocaine", "mescaline" }));
                Assert.That(Chems("PoppyPlants"), Is.EquivalentTo(new[] { "Nutriment", "opium" }));
                Assert.That(Chems("FlyAmanitaPlants"), Is.EquivalentTo(new[] { "Nutriment", "Amatoxin", "psilocybin" }));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 toxin filters (kidney/filter.dm): the robotic kidney upgrade takes toxins out of the blood every tick.
    /// </summary>
    [Test]
    public async Task ToxinFiltersFilterTheBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var item = entMan.SpawnEntity("VgOrganKidneysFilter", map.GridCoords);
            var data = entMan.GetComponent<VgOrganItemComponent>(item).Data;
            Assert.That(data, Is.Not.Null);
            Assert.That(data!.Filter && data.Robotic == 2 && data.Id == VgOrgans.Kidneys);

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            float Left(bool filter)
            {
                var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(human);
                entMan.GetComponent<VgBodyComponent>(human).Organs[VgOrgans.Kidneys].Filter = filter;
                var bloodstream = entMan.GetComponent<Content.Shared.Body.Components.BloodstreamComponent>(human);
                entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution("cyanide", FixedPoint2.New(10)));
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
                Assert.That(solutions.ResolveSolution(human, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood));
                return blood!.GetTotalPrototypeQuantity("cyanide").Float();
            }

            // vg13 removes REM of cyanide a tick.
            Assert.That(Left(false) - Left(true), Is.EqualTo(VgChemistry.Rem).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnthraceneUntableAndColorful()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid table = default;
        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            float Mix(string product, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mix("anthracene", ("zeaxanthin", 2), ("Radium", 2)), Is.EqualTo(4).Within(0.01));
                Assert.That(Mix("untable_mutagen", ("formic_acid", 1), ("phenol", 1), ("Radium", 1)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("colorful_reagent", ("mescaline", 1), ("psilocybin", 1), ("Amatoxin", 1)), Is.EqualTo(3).Within(0.01));
            });

            var glowing = Dosed(entMan, map.GridCoords, "anthracene", 5);
            Assert.That(entMan.HasComponent<VgReagentGlowComponent>(glowing));
            Assert.That(entMan.System<SharedPointLightSystem>().TryGetLight(glowing, out var light) && light.Enabled);

            var colorful = Dosed(entMan, map.GridCoords, "colorful_reagent", 5);
            Assert.That(entMan.TryGetComponent<VgReagentColorComponent>(colorful, out var color));
            Assert.That(VgReagentColorSystem.Colors, Does.Contain(color!.Color));

            table = entMan.SpawnEntity("Table", map.GridCoords);
            Assert.That(entMan.GetComponent<TransformComponent>(table).Anchored);
            var untable = server.ProtoMan.Index<ReagentPrototype>("untable_mutagen");
            new VgMeltTablesTileReaction().TileReact(map.Tile, untable, FixedPoint2.New(5), entMan, null);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(table), "untable mutagen melts the table"));

        await pair.CleanReturnAsync();
    }
}
