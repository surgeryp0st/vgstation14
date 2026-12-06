using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's material reagents (reagents_material.dm): plasma poisoning, iron and zeta dust in blood regeneration,
///     and silicate setting materials back into sheets.
/// </summary>
[TestFixture]
public sealed class VgMaterialReagentsTest
{
    private static EntityUid Dosed(IEntityManager entMan, EntityCoordinates coords, string mob, string reagent, float amount)
    {
        var human = entMan.SpawnEntity(mob, coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(amount)));
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(human, ref ev);
        return human;
    }

    [Test]
    public async Task PlasmaPoisonsAllButPlasmamen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            float Toxin(EntityUid uid) =>
                entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault("Toxin").Float();

            var human = Dosed(entMan, map.GridCoords, "MobHuman", "Plasma", 10);
            var water = Dosed(entMan, map.GridCoords, "MobHuman", "Water", 10);
            var plasmaman = Dosed(entMan, map.GridCoords, "MobPlasmaman", "Plasma", 10);
            var plasmamanWater = Dosed(entMan, map.GridCoords, "MobPlasmaman", "Water", 10);
            Assert.That(Toxin(human) - Toxin(water), Is.EqualTo(1.5f).Within(0.01));
            Assert.That(Toxin(plasmaman), Is.EqualTo(Toxin(plasmamanWater)).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task IronAndZetaDustInBloodRegeneration()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var bloodstream = entMan.System<BloodstreamSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Blood(EntityUid uid)
            {
                var comp = entMan.GetComponent<BloodstreamComponent>(uid);
                Assert.That(solutions.ResolveSolution(uid, comp.BloodSolutionName, ref comp.BloodSolution, out var blood));
                return blood!.GetTotalPrototypeQuantity("Blood").Float();
            }

            float Made(string mob, string reagent)
            {
                var uid = entMan.SpawnEntity(mob, map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(uid);
                var comp = entMan.GetComponent<BloodstreamComponent>(uid);
                bloodstream.TryModifyBloodLevel((uid, comp), FixedPoint2.New(-100));
                bloodstream.TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(10)));
                var before = Blood(uid);
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(uid, ref ev);
                return Blood(uid) - before;
            }

            // vg13 units scaled onto the bloodstream's maximum (600 x 1.2 for 560).
            const float scale = 720f / 560f;
            Assert.Multiple(() =>
            {
                Assert.That(Made("MobHuman", "Water"), Is.EqualTo(0.1f * scale).Within(0.02));
                Assert.That(Made("MobHuman", "Iron"), Is.EqualTo(1.3f * scale).Within(0.02));
                Assert.That(Made("MobHuman", "zetadust"), Is.EqualTo(-0.2f * scale).Within(0.02));
                Assert.That(Made("MobGrey", "zetadust"), Is.EqualTo(1.3f * scale).Within(0.02));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Solidification()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "Aluminium", FixedPoint2.New(4), out _);
            solutions.TryAddReagent(soln.Value, "silica", FixedPoint2.New(6), out _);
            solutions.TryAddReagent(soln.Value, "Silicon", FixedPoint2.New(2), out _);
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("silicate").Float(), Is.EqualTo(36).Within(0.01));

            var steel = new Solution();
            steel.AddReagent("silicate", 20);
            steel.AddReagent("FrostOil", 20);
            steel.AddReagent("Iron", 40);
            var flask = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
            Assert.That(solutions.TryGetSolution(flask, "beaker", out var flaskSoln, out _));
            solutions.TryAddSolution(flaskSoln!.Value, steel);
            Assert.That(flaskSoln.Value.Comp.Solution.GetTotalPrototypeQuantity("Iron").Float(), Is.EqualTo(0));
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var sheets = entMan.AllEntities<MetaDataComponent>()
                .Count(e => e.Comp.EntityPrototype?.ID == "SheetSteel1");
            Assert.That(sheets, Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }
}
