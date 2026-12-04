using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 cooking_machines.dm (VgCookingMachineSystem, VgOvenSystem).</summary>
public sealed class VgCookingMachineTest : InteractionTest
{
    private EntityUid? Find(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>()
            .Where(m => m.EntityPrototype?.ID == id && !m.EntityDeleted)
            .Select(m => (EntityUid?) m.Owner)
            .FirstOrDefault();

    private string NameOf(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityName;

    private async Task<Entity<VgCookingMachineComponent>> Machine(string id)
    {
        await SpawnTarget(id);
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgCookingMachineComponent>(uid));
    }

    [Test]
    public async Task EzBakeOvenMakesPie()
    {
        var oven = await Machine("VgEzBakeOven");
        await InteractUsing("VgProduceTomato");
        // It asks what to make; the tomato stays in hand until then.
        Assert.That(oven.Comp.PendingItem, Is.Not.Null);
        Assert.That(oven.Comp.Active, Is.False);
        var tomato = oven.Comp.PendingItem!.Value;

        await Server.WaitPost(() =>
            SEntMan.System<VgCookingMachineSystem>().Start(oven, tomato, SPlayer, "VgFoodCustomizableCookPie"));
        Assert.That(oven.Comp.Active);
        await RunTicks(Pair.SecondsToTicks(16));
        Assert.That(oven.Comp.Active, Is.False);
        var pie = Find("VgFoodCustomizableCookPie");
        Assert.That(pie, Is.Not.Null);
        Assert.That(NameOf(pie!.Value), Is.EqualTo("tomato pie"));
    }

    [Test]
    public async Task GrillGrills()
    {
        var grill = await Machine("VgGrill");
        await InteractUsing("VgProduceTomato");
        Assert.That(grill.Comp.Active);
        await RunTicks(Pair.SecondsToTicks(22));
        Assert.That(grill.Comp.Active, Is.False);
        var tomato = Find("VgProduceTomato");
        Assert.That(tomato, Is.Not.Null);
        Assert.That(NameOf(tomato!.Value), Is.EqualTo("grilled tomato"));
        Assert.That(SEntMan.HasComponent<VgDeepFriedComponent>(tomato.Value));

        // vg13 foodNesting: it won't grill it twice.
        Assert.That(SEntMan.System<VgCookingMachineSystem>().Validate(grill, tomato.Value), Is.EqualTo("vg-cook-already-grilled"));
    }

    [Test]
    public async Task CerealMakerAndConfectionator()
    {
        var cereal = await Machine("VgCerealMaker");
        await InteractUsing("VgProduceTomato");
        Assert.That(cereal.Comp.Active);
        await RunTicks(Pair.SecondsToTicks(16));
        var box = Find("VgFoodCereal");
        Assert.That(box, Is.Not.Null);
        Assert.That(NameOf(box!.Value), Is.EqualTo("tomato cereal"));
        Assert.That(SEntMan.GetComponent<VgFoodCopyComponent>(box.Value).Proto, Is.EqualTo("VgProduceTomato"));

        var sugar = await Machine("VgConfectionator");
        await InteractUsing("VgFoodCheesewedge");
        Assert.That(sugar.Comp.Active);
        await RunTicks(Pair.SecondsToTicks(11));
        var copy = Find("VgFoodDeepfryholder");
        Assert.That(copy, Is.Not.Null);
        Assert.That(NameOf(copy!.Value), Is.EqualTo("sugar cheese wedge"));
        // The original comes back out.
        Assert.That(Find("VgFoodCheesewedge"), Is.Not.Null);
        Assert.That(SEntMan.System<VgCookingMachineSystem>().Reagents(sugar), Is.LessThan(300f));
    }

    [Test]
    public async Task StillMakesWine()
    {
        var still = await Machine("VgStill");
        var sys = SEntMan.System<VgCookingMachineSystem>();
        await Server.WaitPost(() =>
        {
            var cheese = SEntMan.SpawnEntity("VgFoodCheesewedge", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(sys.Validate(still, cheese), Is.EqualTo("vg-cook-not-grown"));
            var tomato = SEntMan.SpawnEntity("VgProduceTomato", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(sys.Validate(still, tomato), Is.Null);
            sys.Start(still, tomato, null, "VgDrinkBottleCustomizableWine");
        });
        await RunTicks(Pair.SecondsToTicks(16));
        var wine = Find("VgDrinkBottleCustomizableWine");
        Assert.That(wine, Is.Not.Null);
        Assert.That(NameOf(wine!.Value), Is.EqualTo("tomato wine"));
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(wine.Value, "drink", out _, out var drink));
        Assert.That(drink!.GetTotalPrototypeQuantity("Wine").Float(), Is.EqualTo(50f));
    }

    [Test]
    public async Task OvenHeatsAContainer()
    {
        await SpawnTarget("VgOven");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var oven = SEntMan.GetComponent<VgOvenComponent>(uid);
        var sys = SEntMan.System<VgOvenSystem>();

        await InteractUsing("LargeBeaker");
        await RunTicks(1);
        Assert.That(oven.On);
        var beaker = sys.Within((uid, oven));
        Assert.That(beaker, Is.Not.Null);

        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        await Server.WaitPost(() =>
        {
            Assert.That(solutions.TryGetSolution(beaker!.Value, "beaker", out var soln, out _));
            Assert.That(solutions.TryAddReagent(soln!.Value, "Water", 50, out _, 293.15f));
            solutions.SetTemperature(soln.Value, 293.15f);
        });
        // The APC ramps up to the oven's 5 kW first (SS14's supply ramp), then it heats.
        await RunTicks(Pair.SecondsToTicks(20));
        Assert.That(solutions.TryGetSolution(beaker!.Value, "beaker", out _, out var heated));
        Assert.That(heated!.Temperature, Is.GreaterThan(300f));
        Assert.That(heated.Temperature, Is.LessThanOrEqualTo(oven.Limit + 0.01f));

        // A click turns it off, the next takes the beaker out.
        await Interact();
        Assert.That(oven.On, Is.False);
        await Interact();
        Assert.That(sys.Within((uid, oven)), Is.Null);
    }
}
