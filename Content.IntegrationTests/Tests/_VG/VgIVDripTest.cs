using System.Numerics;
using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Life;
using Content.Shared._VG.Medical;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's IV drip, roller bed and stasis bag.
/// </summary>
[TestFixture]
[TestOf(typeof(VgIVDripSystem))]
public sealed class VgIVDripTest
{
    [Test]
    public async Task DripsDrawsAndRipsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drips = entMan.System<VgIVDripSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var bloodstream = entMan.System<BloodstreamSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var xforms = entMan.System<SharedTransformSystem>();

            var dripUid = entMan.SpawnEntity("VgIVDrip", map.GridCoords);
            var drip = new Entity<VgIVDripComponent>(dripUid, entMan.GetComponent<VgIVDripComponent>(dripUid));
            var patient = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Assert.That(drips.TryGetDripSolution(beaker, out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "bicaridine", 10, out _);
            Assert.That(containers.Insert(beaker, containers.GetContainer(dripUid, VgIVDripComponent.ContainerId)));
            drips.Attach(drip, patient);

            // Mixed chemicals go in at their metabolism rate, 0.2 units a process.
            drips.Process(drip);
            var blood = entMan.GetComponent<BloodstreamComponent>(patient);
            Assert.That(solutions.ResolveSolution(patient, blood.BloodSolutionName, ref blood.BloodSolution, out var vessel));
            Assert.That(vessel!.GetTotalPrototypeQuantity("bicaridine"), Is.EqualTo(FixedPoint2.New(0.2f)));
            Assert.That(soln.Value.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(9.8f)));

            // Drawing takes blood out of the patient and into the beaker.
            solutions.RemoveAllSolution(soln.Value);
            drip.Comp.Injecting = false;
            var before = bloodstream.GetBloodLevel(patient);
            drips.Process(drip);
            Assert.Multiple(() =>
            {
                Assert.That(bloodstream.GetBloodLevel(patient), Is.LessThan(before));
                Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("Blood"), Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("bicaridine"), Is.EqualTo(FixedPoint2.Zero));
            });

            // Nothing but blood goes back in, faster.
            drip.Comp.Injecting = true;
            var drawn = soln.Value.Comp.Solution.Volume;
            drips.Process(drip);
            Assert.That(soln.Value.Comp.Solution.Volume, Is.LessThan(drawn));
            Assert.That(bloodstream.GetBloodLevel(patient), Is.EqualTo(before).Within(0.01f));

            // Walk off with the needle in: it comes out with 3 brute on an arm.
            xforms.SetCoordinates(patient, new EntityCoordinates(map.Grid, new Vector2(4.5f, 0.5f)));
            var bruteBefore = damageable.GetAllDamage(patient).DamageDict.TryGetValue("Brute", out var b) ? b : FixedPoint2.Zero;
            drips.Process(drip);
            Assert.Multiple(() =>
            {
                Assert.That(drip.Comp.Attached, Is.Null);
                Assert.That(damageable.GetAllDamage(patient).DamageDict["Brute"] - bruteBefore, Is.EqualTo(FixedPoint2.New(3)));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DripRidesTheRollerBed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drips = entMan.System<VgIVDripSystem>();
            var xforms = entMan.System<SharedTransformSystem>();
            var bed = entMan.SpawnEntity("VgRollerBed", map.GridCoords);
            var drip = entMan.SpawnEntity("VgIVDrip", map.GridCoords);
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);

            drips.AttachToBed((bed, entMan.GetComponent<VgRollerBedComponent>(bed)),
                (drip, entMan.GetComponent<VgIVDripComponent>(drip)), user);
            Assert.That(entMan.GetComponent<VgRollerBedComponent>(bed).IV, Is.EqualTo(drip));

            xforms.SetCoordinates(bed, new EntityCoordinates(map.Grid, new Vector2(3.5f, 0.5f)));
            Assert.That(xforms.GetWorldPosition(drip).X, Is.EqualTo(xforms.GetWorldPosition(bed).X - 2 / 32f).Within(0.01f));

            // The bed going away leaves the drip standing.
            entMan.DeleteEntity(bed);
            Assert.That(entMan.EntityExists(drip));
            Assert.That(entMan.GetComponent<VgIVDripComponent>(drip).Bed, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StasisBagStopsLife()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid bag = default;
        await server.WaitAssertion(() =>
        {
            var life = entMan.System<VgLifeSystem>();
            var storage = entMan.System<SharedEntityStorageSystem>();
            var damageable = entMan.System<DamageableSystem>();
            bag = entMan.SpawnEntity("VgStasisBag", map.GridCoords);
            var patient = entMan.SpawnEntity("MobHuman", map.GridCoords);

            Assert.That(storage.Insert(patient, bag));
            storage.CloseStorage(bag);
            Assert.That(life.InStasis(patient));

            for (var i = 0; i < 5; i++)
                life.RunTick((patient, entMan.GetComponent<VgLifeComponent>(patient)));

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VgStasisBagComponent>(bag).Used, Is.EqualTo(5));
                Assert.That(entMan.GetComponent<VgBodyComponent>(patient).BrainLoss, Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(damageable.GetAllDamage(patient).DamageDict["Clone"].Float(), Is.EqualTo(0.5f).Within(0.02f));
                // No breathing in the bag, so no suffocation in the test map's vacuum.
                Assert.That((damageable.GetAllDamage(patient).DamageDict.TryGetValue("Oxygen", out var oxy) ? oxy.Float() : 0f), Is.Zero);
            });

            // Once used, opening it ruins it.
            storage.OpenStorage(bag);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(bag), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
