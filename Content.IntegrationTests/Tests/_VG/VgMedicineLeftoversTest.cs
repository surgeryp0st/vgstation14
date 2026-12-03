using System.Collections.Generic;
using System.Linq;
using Content.Server.Body.Components;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared._VG.Radiation;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 medicines from the "leftovers" batch: wound healing, clamping, clotting, radiation shielding, the crit-only
///     preslomite and the saline and trinitrine recipe chains.
/// </summary>
[TestFixture]
public sealed class VgMedicineLeftoversTest
{
    private static void LifeTick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    private static float Damage(IEntityManager entMan, EntityUid uid, string type)
    {
        return entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault(type).Float();
    }

    private static void Inject(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
            .TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
    }

    private static EntityUid Human(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates coords)
    {
        var human = entMan.SpawnEntity("MobHuman", coords);
        entMan.RemoveComponent<VgBreathingComponent>(human);
        return human;
    }

    private static void Cut(IEntityManager entMan, IPrototypeManager protoMan, EntityUid uid, float amount)
    {
        var slash = new DamageSpecifier(protoMan.Index<DamageTypePrototype>("Slash"), amount);
        entMan.System<DamageableSystem>().TryChangeDamage(uid, slash.WithVgZone(VgLimbs.Chest), true);
    }

    [Test]
    public async Task MorathialHealsEveryWound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = Human(entMan, map.GridCoords);
            Cut(entMan, server.ProtoMan, human, 10);
            var before = Damage(entMan, human, "Brute");

            Inject(entMan, human, "morathial", 5);
            LifeTick(entMan, human);

            Assert.That(Damage(entMan, human, "Brute"), Is.LessThan(before - 0.15f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StabilizineClampsAndClottingAgentStopsBleeding()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var clamped = Human(entMan, map.GridCoords);
            Cut(entMan, server.ProtoMan, clamped, 10);
            var chest = entMan.GetComponent<VgBodyComponent>(clamped).Limbs[VgLimbs.Chest];
            Assert.That(chest.Status & VgLimbStatus.Bleeding, Is.Not.EqualTo((VgLimbStatus) 0));

            Inject(entMan, clamped, "stabilizine", 5);
            LifeTick(entMan, clamped);
            Assert.That(chest.Wounds.Where(w => !w.Clamped), Is.Empty);

            var clotted = Human(entMan, map.GridCoords);
            Inject(entMan, clotted, "clotting_agent", 5);
            Cut(entMan, server.ProtoMan, clotted, 10);
            var clottedChest = entMan.GetComponent<VgBodyComponent>(clotted).Limbs[VgLimbs.Chest];
            Assert.That(clottedChest.Status & VgLimbStatus.Bleeding, Is.EqualTo((VgLimbStatus) 0));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LithotorcrazineHalvesRadiation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var plain = Human(entMan, map.GridCoords);
            var shielded = Human(entMan, map.GridCoords);
            Inject(entMan, shielded, "lithotorcrazine", 5);

            var radiation = entMan.System<VgRadiationSystem>();
            radiation.Add(plain, 20);
            radiation.Add(shielded, 20);

            Assert.That(entMan.GetComponent<VgRadiationComponent>(shielded).Radiation,
                Is.EqualTo(entMan.GetComponent<VgRadiationComponent>(plain).Radiation / 2).Within(0.01));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PreslomiteOnlyTreatsNearCrit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var damageable = entMan.System<DamageableSystem>();
            var healthy = Human(entMan, map.GridCoords);
            var dying = Human(entMan, map.GridCoords);

            var tox = new DamageSpecifier();
            tox.DamageDict["Toxin"] = 10;
            damageable.TryChangeDamage(healthy, tox, true, false);

            var lots = new DamageSpecifier();
            lots.DamageDict["Toxin"] = 95;
            damageable.TryChangeDamage(dying, lots, true, false);

            Inject(entMan, healthy, "preslomite", 5);
            Inject(entMan, dying, "preslomite", 5);
            LifeTick(entMan, healthy);
            LifeTick(entMan, dying);

            Assert.Multiple(() =>
            {
                Assert.That(Damage(entMan, healthy, "Toxin"), Is.EqualTo(10).Within(0.01));
                // adjustToxLoss(-2 * REM)
                Assert.That(Damage(entMan, dying, "Toxin"), Is.EqualTo(94).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SalineAndTrinitrineRecipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            Solution Mix(params (string Reagent, float Amount)[] reagents)
            {
                var beaker = entMan.SpawnEntity("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var soln, out _));
                foreach (var (reagent, amount) in reagents)
                {
                    solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(amount), out _);
                }

                return soln!.Value.Comp.Solution;
            }

            var saline = Mix(("Water", 20), ("TableSalt", 5), ("Ammonia", 2));
            var trinitrine = Mix(("Cornoil", 3), ("SulfuricAcid", 2), ("Water", 3), ("Nitrogen", 5));

            Assert.Multiple(() =>
            {
                Assert.That(saline.GetTotalPrototypeQuantity("Saline").Float(), Is.EqualTo(20).Within(0.01));
                Assert.That(trinitrine.GetTotalPrototypeQuantity("trinitrine").Float(), Is.EqualTo(5).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }
}
