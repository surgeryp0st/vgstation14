using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     The last of vg13's medicines: adminordrazine, degenerate calcium, equalizone, and their recipes.
/// </summary>
[TestFixture]
public sealed class VgLastMedicinesTest
{
    private static EntityUid Hurt(IEntityManager entMan, EntityCoordinates coords, float brute, float burn, float toxin)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        var hurt = new DamageSpecifier();
        hurt.DamageDict["Brute"] = brute;
        hurt.DamageDict["Burn"] = burn;
        hurt.DamageDict["Toxin"] = toxin;
        entMan.System<DamageableSystem>().TryChangeDamage(human, hurt, true);
        return human;
    }

    private static void Dose(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        entMan.System<BloodstreamSystem>().TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    [Test]
    public async Task AdminordrazineAndEqualizone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.System<DamageableSystem>();
            float Damage(EntityUid uid, string type) => damageable.GetAllDamage(uid).DamageDict.GetValueOrDefault(type).Float();

            var admin = Hurt(entMan, map.GridCoords, 20, 20, 20);
            Dose(entMan, admin, "adminordrazine", 10);
            Assert.That(Damage(admin, "Toxin"), Is.LessThanOrEqualTo(15.01f));
            Assert.That(Damage(admin, "Brute"), Is.LessThan(20));

            // 30 brute and nothing else: each type moves halfway to the average of 10, against a body left to itself.
            var equal = Hurt(entMan, map.GridCoords, 30, 0, 0);
            Dose(entMan, equal, "equalizone", 10);
            var control = Hurt(entMan, map.GridCoords, 30, 0, 0);
            Dose(entMan, control, "Water", 10);
            Assert.That(Damage(equal, "Burn") - Damage(control, "Burn"), Is.EqualTo(5).Within(0.15));
            Assert.That(Damage(equal, "Toxin") - Damage(control, "Toxin"), Is.EqualTo(5).Within(0.3));
            Assert.That(Damage(control, "Brute") - Damage(equal, "Brute"), Is.EqualTo(10).Within(0.3));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DegenerateCalcium()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            // Badly hurt: the unbroken organic bones harden.
            var hurt = Hurt(entMan, map.GridCoords, 60, 0, 0);
            var body = entMan.GetComponent<VgBodyComponent>(hurt);
            var before = body.Limbs.ToDictionary(l => l.Key, l => l.Value.MinBrokenDamage);
            Dose(entMan, hurt, "degeneratecalcium", 10);
            Assert.That(body.Limbs.Any(l => (l.Value.Status & VgLimbStatus.Broken) == 0 &&
                                            l.Value.MinBrokenDamage > before[l.Key]));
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
                Assert.That(Mix("piccolyn", 0, ("Copper", 1), ("tungsten", 1), ("Fluorine", 1)), Is.EqualTo(1).Within(0.01));
                Assert.That(Mix("degeneratecalcium", 370, ("Milk", 2), ("UnstableMutagen", 2)), Is.EqualTo(2).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
