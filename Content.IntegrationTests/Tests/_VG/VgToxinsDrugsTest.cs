using System.Linq;
using Content.Server._VG.Chemistry;
using Content.Shared.Temperature.Systems;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Life;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     More of vg13's toxins and drugs: chef's special, honk serum, liquid PCP, mint, metatable mutagen and recipes.
/// </summary>
[TestFixture]
public sealed class VgToxinsDrugsTest
{
    private static EntityUid Mob(IEntityManager entMan, EntityCoordinates coords, string reagent, float amount)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(amount)));
        return human;
    }

    private static void Tick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    [Test]
    public async Task InTheBody()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mobState = entMan.System<MobStateSystem>();

            // Chef's special does nothing until 165 ticks in, then kills.
            var chef = Mob(entMan, map.GridCoords, "chefspecial", 5);
            Tick(entMan, chef);
            Assert.That(mobState.IsAlive(chef));
            entMan.GetComponent<VgMetabolismComponent>(chef).Ticks["chefspecial"] = 166;
            Tick(entMan, chef);
            Assert.That(mobState.IsDead(chef));

            // Honk serum overdosed: clumsy for good.
            var honk = Mob(entMan, map.GridCoords, "honkserum", 60);
            Tick(entMan, honk);
            Assert.That(entMan.System<StatusEffectsSystem>().TryGetStatusEffect(honk, "StatusEffectClumsyClown", out _));

            // Liquid PCP: harm intent.
            var pcp = Mob(entMan, map.GridCoords, "liquidpcp", 5);
            Tick(entMan, pcp);
            Assert.That(entMan.System<VgCombatSystem>().GetIntent(pcp), Is.EqualTo(VgIntent.Harm));

            // Mint essence cools a hot body down, but never below 310 K.
            var mint = Mob(entMan, map.GridCoords, "mintessence", 5);
            var temperature = entMan.GetComponent<TemperatureComponent>(mint);
            entMan.System<SharedTemperatureSystem>().VgSetTemperature((mint, temperature), 330);
            Tick(entMan, mint);
            Assert.That(temperature.Temperature, Is.LessThan(330));
            var control = Mob(entMan, map.GridCoords, "Water", 5);
            var controlTemperature = entMan.GetComponent<TemperatureComponent>(control);
            entMan.System<SharedTemperatureSystem>().VgSetTemperature((mint, temperature), 305);
            entMan.System<SharedTemperatureSystem>().VgSetTemperature((control, controlTemperature), 305);
            Tick(entMan, mint);
            Tick(entMan, control);
            Assert.That(temperature.Temperature, Is.EqualTo(controlTemperature.Temperature).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MetatableReshapesTables()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();

        EntityUid table = default;
        await server.WaitAssertion(() =>
        {
            table = entMan.SpawnEntity("Table", map.GridCoords);
            new VgReshapeTablesTileReaction().TileReact(map.Tile, proto.Index<ReagentPrototype>("metatable_mutagen"),
                FixedPoint2.New(5), entMan, null);
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(table));
            var tables = entMan.AllEntities<MetaDataComponent>()
                .Count(e => e.Comp.EntityPrototype?.ID is { } id && id.StartsWith("Table"));
            Assert.That(tables, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Recipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            float Mix(string product, float temperature, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                if (temperature > 0)
                    solutions.SetTemperature(soln!.Value, temperature);
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mix("minttoxin", 380, ("mintessence", 20)), Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("honkserum", 0, ("JuiceBanana", 1), ("inacusiate", 1), ("alkysine", 1)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("liquidpcp", 480, ("hyperzine", 5), ("MindbreakerToxin", 5)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("bicarodyne", 0, ("bicarodyne", 1), ("bicaridine", 5)), Is.EqualTo(6).Within(0.01));
                Assert.That(Mix("metastable_mutagen", 0, ("UnstableMutagen", 1), ("charcoal", 1), ("Enzyme", 5)), Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("metatable_mutagen", 0, ("untable_mutagen", 1), ("charcoal", 1), ("Enzyme", 5)), Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("HippiesDelight", 0, ("psilocybin", 1), ("GargleBlaster", 1)), Is.EqualTo(2).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
