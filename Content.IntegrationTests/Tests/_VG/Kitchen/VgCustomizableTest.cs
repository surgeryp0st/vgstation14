using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 customizables.dm (VgCustomizableSystem).</summary>
public sealed class VgCustomizableTest : InteractionTest
{
    private EntityUid? Find(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>()
            .Where(m => m.EntityPrototype?.ID == id && !m.EntityDeleted)
            .Select(m => (EntityUid?) m.Owner)
            .FirstOrDefault();

    [Test]
    public async Task SandwichFromBreadAndTomato()
    {
        await SpawnTarget("VgFoodBreadslice");
        await InteractUsing("VgProduceTomato");
        await RunTicks(1);

        var sandwich = Find("VgFoodCustomizableSandwich");
        Assert.That(sandwich, Is.Not.Null);
        var comp = SEntMan.GetComponent<VgCustomizableComponent>(sandwich!.Value);
        Assert.That(comp.Fillings, Has.Count.EqualTo(1));
        Assert.That(comp.AddTop, Is.False);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(sandwich.Value).EntityName, Is.EqualTo("tomato sandwich"));
        Assert.That(Find("VgFoodBreadslice"), Is.Null);

        // The bread's and the tomato's reagents went into it.
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(sandwich.Value, "food", out _, out var solution));
        Assert.That(solution!.Volume.Float(), Is.GreaterThan(3f));

        // A second slice is the top, then cheese is a second filling.
        await Server.WaitPost(() =>
        {
            Target = SEntMan.GetNetEntity(sandwich.Value);
        });
        await InteractUsing("VgFoodBreadslice");
        Assert.That(comp.AddTop);
        Assert.That(comp.Fillings, Has.Count.EqualTo(1));
        await InteractUsing("VgFoodCheesewedge");
        Assert.That(comp.Fillings, Has.Count.EqualTo(2));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(sandwich.Value).EntityName,
            Is.EqualTo("tomato and cheese wedge sandwich"));

        // No sandwiches in sandwiches.
        await InteractUsing("VgFoodCustomizableSandwich");
        Assert.That(comp.Fillings, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task SomethingOnAPlate()
    {
        await SpawnTarget("VgTrashPlate");
        await InteractUsing("VgFoodCheesewedge");
        await RunTicks(1);

        var dish = Find("VgFoodCustomizableFullycustom");
        Assert.That(dish, Is.Not.Null);
        var comp = SEntMan.GetComponent<VgCustomizableComponent>(dish!.Value);
        Assert.That(comp.PlateState, Is.Not.Null);
        Assert.That(comp.Fillings.Single().Proto, Is.EqualTo("VgFoodCheesewedge"));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(dish.Value).EntityName, Is.EqualTo("cheese wedge"));

        // Only one thing goes on a plate.
        await Server.WaitPost(() => Target = SEntMan.GetNetEntity(dish.Value));
        await InteractUsing("VgProduceTomato");
        Assert.That(comp.Fillings, Has.Count.EqualTo(1));
    }
}
