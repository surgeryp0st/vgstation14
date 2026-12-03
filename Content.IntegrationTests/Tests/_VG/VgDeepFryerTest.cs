#nullable enable
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 deep fryer (cooking_machines.dm): food fries for 17 s and comes out deep fried, at least 100 C, with corn oil
///     from the vat in it; non-food is refused and beakers are left to pour.
/// </summary>
[TestFixture]
public sealed class VgDeepFryerTest
{
    [Test]
    public async Task FriesFood()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid fryer = default, food = default, crowbar = default, beaker = default, user = default;
        await server.WaitPost(() =>
        {
            fryer = entMan.SpawnEntity("VgDeepFryer", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(fryer, false);
            var at = new EntityCoordinates(map.Grid, 0.5f, -0.5f);
            food = entMan.SpawnEntity("FoodBreadPlainSlice", at);
            crowbar = entMan.SpawnEntity("Crowbar", at);
            beaker = entMan.SpawnEntity("Beaker", at);
            user = entMan.SpawnEntity(null, at);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var coords = entMan.GetComponent<TransformComponent>(fryer).Coordinates;
            // Mapped with 300 units of corn oil.
            var sys = entMan.System<Content.Server._VG.Kitchen.VgDeepFryerSystem>();
            Assert.That(sys.Oil((fryer, entMan.GetComponent<VgDeepFryerComponent>(fryer))), Is.EqualTo(300f));
            var ev = new InteractUsingEvent(user, crowbar, fryer, coords);
            entMan.EventBus.RaiseLocalEvent(fryer, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(crowbar).ParentUid, Is.Not.EqualTo(fryer));

            ev = new InteractUsingEvent(user, beaker, fryer, coords);
            entMan.EventBus.RaiseLocalEvent(fryer, ev);
            Assert.That(ev.Handled, Is.False, "beakers pour, through SS14's transfer");

            ev = new InteractUsingEvent(user, food, fryer, coords);
            entMan.EventBus.RaiseLocalEvent(fryer, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<VgDeepFryerComponent>(fryer).CookEnd, Is.Not.Null);
        });

        await pair.RunSeconds(18);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgDeepFryerComponent>(fryer).CookEnd, Is.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(food).EntityName, Does.StartWith("deep fried "));
            Assert.That(entMan.HasComponent<VgDeepFriedComponent>(food), Is.True);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(food, entMan.GetComponent<EdibleComponent>(food).Solution, out _, out var solution));
            Assert.That(solution!.GetTotalPrototypeQuantity("Cornoil").Float(), Is.GreaterThan(0f));
            Assert.That(solution.Temperature, Is.GreaterThanOrEqualTo(373.15f));
        });

        await pair.CleanReturnAsync();
    }
}
