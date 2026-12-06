using System.Collections.Generic;
using Content.Server._VG.Chemistry;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's food reagents SS14 lacks (reagents_food.dm), their effects in the body and their recipes.
/// </summary>
[TestFixture]
public sealed class VgFoodReagentsTest
{
    [Test]
    public async Task MapleSyrupHeals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.System<DamageableSystem>();
            float Damage(EntityUid uid, string type) =>
                damageable.GetAllDamage(uid).DamageDict.GetValueOrDefault(type).Float();

            (float Brute, float Toxin) Healed(string reagent)
            {
                var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(human);
                var hurt = new DamageSpecifier();
                hurt.DamageDict["Brute"] = 20;
                hurt.DamageDict["Toxin"] = 10;
                damageable.TryChangeDamage(human, hurt, true);
                var brute = Damage(human, "Brute");
                var toxin = Damage(human, "Toxin");

                entMan.System<BloodstreamSystem>().TryAddToBloodstream(human, new Solution(reagent, FixedPoint2.New(10)));
                var ev = new VgLifeTickEvent(1);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
                return (brute - Damage(human, "Brute"), toxin - Damage(human, "Toxin"));
            }

            // adjustToxLoss(-2 * REM), adjustBruteLoss(-3 * REM), on top of whatever the body does by itself.
            var syrup = Healed("maple_syrup");
            var water = Healed("Water");
            Assert.That(syrup.Toxin - water.Toxin, Is.EqualTo(1).Within(0.01));
            Assert.That(syrup.Brute - water.Brute, Is.EqualTo(1.5f).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VolumeRangesAndFirstOf()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var low = new VgMessage { Message = "vg-zam-throat-hot", MinVolume = 1, MaxVolume = 15 };
            var high = new VgMessage { Message = "vg-zam-throat-hot", MinVolume = 31 };
            Assert.Multiple(() =>
            {
                Assert.That(low.InVolumeRange(10));
                Assert.That(low.InVolumeRange(15.5f), Is.False);
                Assert.That(high.InVolumeRange(30), Is.False);
                Assert.That(high.InVolumeRange(100));
            });

            // The first effect whose chance rolls is the only one applied.
            var applied = new List<string>();
            var args = new VgReagentArgs(server.EntMan, EntityUid.Invalid, "spaghetti", FixedPoint2.New(1), 0,
                (_, _) => { }, new List<string>(), AddReagent: (id, _) => applied.Add(id));
            new VgFirstOf
            {
                Effects =
                {
                    new VgAddReagent { Chance = 0, Reagent = "a", Amount = 1 },
                    new VgAddReagent { Reagent = "b", Amount = 1 },
                    new VgAddReagent { Reagent = "c", Amount = 1 },
                },
            }.Apply(args);
            Assert.That(applied, Is.EqualTo(new[] { "b" }));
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
                Assert.That(Mix("Mead", 0, ("honey", 5), ("Water", 5), ("Enzyme", 5)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("cinnamonwhisky", 0, ("Whiskey", 10), ("cinnamon", 2)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("priaxate", 0, ("gravy", 5), ("Tricordrazine", 5)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("caramel", 0, ("Sugar", 5)), Is.EqualTo(0));
                Assert.That(Mix("caramel", 450, ("Sugar", 5)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("Mustard", 0, ("mustard_powder", 4), ("TableSalt", 1), ("Vinegar", 1)), Is.EqualTo(8).Within(0.01));
                Assert.That(Mix("zammild", 0, ("zamspices", 3), ("formic_acid", 2)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("zamspicytoxin", 0, ("zammild", 3), ("PolytrinicAcid", 2), ("UnstableMutagen", 5)), Is.EqualTo(3).Within(0.01));
                Assert.That(Mix("tonio", 0, ("Coffee", 5), ("JuiceLime", 1), ("JuiceTomato", 1), ("JuiceLemon", 1), ("JuiceWatermelon", 1), ("honey", 1)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("passione", 0, ("cappuccino", 5), ("Gold", 1), ("honey", 5)), Is.EqualTo(10).Within(0.01));
                Assert.That(Mix("hell_ramen", 0, ("CapsaicinOil", 1), ("HotRamen", 6)), Is.EqualTo(6).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
