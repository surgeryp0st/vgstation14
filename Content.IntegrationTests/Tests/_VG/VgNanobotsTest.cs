using System.Collections.Generic;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 nanobots (nanobots.yml): medical nanobots' healing and overdose, and the misc chemicals with them.</summary>
[TestFixture]
public sealed class VgNanobotsTest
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

    private static float Blood(IEntityManager entMan, EntityUid uid, string reagent)
    {
        var bloodstream = entMan.GetComponent<BloodstreamComponent>(uid);
        var solution = bloodstream.BloodSolution!.Value;
        return solution.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float();
    }

    [Test]
    public async Task MedicalNanobots()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.System<DamageableSystem>();

            // A broken arm and 20 toxin: the bone is set, 5 toxin healed, and nanobots used up for both.
            var patient = Mob(entMan, map.GridCoords, "mednanobots", 4);
            var body = entMan.GetComponent<VgBodyComponent>(patient);
            entMan.System<SharedVgBodySystem>().Fracture((patient, body), body.Limbs["l_arm"]);
            var tox = new DamageSpecifier();
            tox.DamageDict["Toxin"] = 20;
            damageable.TryChangeDamage(patient, tox, true, false);

            Tick(entMan, patient);
            Assert.That(body.Limbs["l_arm"].Status & VgLimbStatus.Broken, Is.EqualTo(VgLimbStatus.None));
            Assert.That(damageable.GetAllDamage(patient).DamageDict["Toxin"].Float(), Is.EqualTo(15f).Within(0.01f));
            Assert.That(Blood(entMan, patient, "mednanobots"), Is.LessThan(4f - 0.3f), "0.1 for the bone, 0.25 for the healing");

            // Held between 6 and 20 units, the body slowly turns machine.
            var overdose = Mob(entMan, map.GridCoords, "mednanobots", 10);
            Tick(entMan, overdose);
            Assert.That(entMan.GetComponent<VgNanobotsComponent>(overdose).PercentMachine, Is.EqualTo(0.5f).Within(0.01f));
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

            float Mix(string product, params (string Id, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("BluespaceBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (id, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, id, FixedPoint2.New(amount), out _);
                }
                return soln!.Value.Comp.Solution.GetTotalPrototypeQuantity(product).Float();
            }

            Assert.Multiple(() =>
            {
                Assert.That(Mix("nanobots", ("nanites", 1), ("Uranium", 10), ("Gold", 10), ("Nutriment", 10), ("Silicon", 10)),
                    Is.EqualTo(2).Within(0.01));
                Assert.That(Mix("mednanobots", ("nanobots", 1), ("DoctorsDelight", 5)), Is.EqualTo(2.5).Within(0.01));
                Assert.That(Mix("sodiumsilicate", ("Sodium", 2), ("silica", 3), ("Oxygen", 1)), Is.EqualTo(5).Within(0.01));
                Assert.That(Mix("calciumhydroxide", ("Water", 1), ("calciumoxide", 1)), Is.EqualTo(1).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
