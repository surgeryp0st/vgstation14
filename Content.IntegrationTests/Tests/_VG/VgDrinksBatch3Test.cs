using System.Collections.Generic;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's third batch of drinks and cocktails (drinks_vg.yml): recipes, and the drinks with their own on_mob_life.
/// </summary>
[TestFixture]
public sealed class VgDrinksBatch3Test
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

    private static float Toxin(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault("Toxin").Float();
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
            // Real jungle juice draws toxin damage up to 15, 2.5 a tick, and holds it there.
            var jungle = Mob(entMan, map.GridCoords, "junglejuice", 30);
            Tick(entMan, jungle);
            Assert.That(Toxin(entMan, jungle), Is.EqualTo(2.5f).Within(0.01f));
            for (var i = 0; i < 10; i++)
            {
                Tick(entMan, jungle);
            }
            Assert.That(Toxin(entMan, jungle), Is.EqualTo(15f).Within(0.01f));

            // Discount Dan's whiskey: at least 0.3 toxin a tick past 26 units.
            var dans = Mob(entMan, map.GridCoords, "dans_whiskey", 40);
            Tick(entMan, dans);
            Assert.That(Toxin(entMan, dans), Is.GreaterThanOrEqualTo(0.3f - 0.001f));

            // Thirteen Loko: wakes you up and makes you jittery.
            var status = entMan.System<VgStatusSystem>();
            var loko = Mob(entMan, map.GridCoords, "thirteenloko", 10);
            status.AdjustDrowsiness(loko, 20);
            Tick(entMan, loko);
            Assert.That(entMan.GetComponent<VgStatusComponent>(loko).Drowsiness, Is.LessThan(20 - 6));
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
                Assert.That(Mix("wwine", 0, ("Enzyme", 5), ("ggrapejuice", 10)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("lemondrop", 0, ("JuiceLemon", 1), ("triplesec", 1), ("Vodka", 1)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("americano", 0, ("SodaWater", 1), ("Wine", 1), ("bitters", 1)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("junglejuice", 0, ("JuiceBerryPoison", 1), ("ScrewdriverCocktail", 1)), Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("blobbeer", 340, ("blobanine", 1), ("Sugar", 1)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("blisterol", 0, ("Aluminium", 1), ("Copper", 1), ("WeldingFuel", 2)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("oldcuban", 0, ("Rum", 3), ("mintessence", 1), ("Champagne", 2), ("JuiceLime", 1), ("bitters", 1)),
                    Is.EqualTo(8).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
