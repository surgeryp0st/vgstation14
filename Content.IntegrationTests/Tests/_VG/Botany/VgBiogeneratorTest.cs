using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 biogenerator.dm (VgBiogeneratorSystem).</summary>
public sealed class VgBiogeneratorTest : InteractionTest
{
    private async Task<Entity<VgBiogeneratorComponent>> SpawnBiogenerator()
    {
        await SpawnTarget("Biogenerator");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgBiogeneratorComponent>(uid));
    }

    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task RecipesAreValid()
    {
        var protos = Server.ProtoMan;
        foreach (var recipe in protos.EnumeratePrototypes<VgBiogenRecipePrototype>())
        {
            Assert.That(recipe.Reagent != null ^ recipe.Result != null, $"{recipe.ID} needs a reagent or a result");
            if (recipe.Result is { } result)
                Assert.That(protos.HasIndex(result), $"{recipe.ID} makes {result}, which doesn't exist");
        }
    }

    [Test]
    public async Task PlantBagClickEmptiesIntoIt()
    {
        var bio = await SpawnBiogenerator();
        var bag = SEntMan.GetEntity(await PlaceInHands("PlantBag"));
        await Server.WaitPost(() =>
        {
            var storage = SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            for (var i = 0; i < 3; i++)
            {
                var apple = SEntMan.SpawnEntity("VgProduceApple", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                Assert.That(storage.Insert(bag, apple, out _, playSound: false));
            }
        });

        await Interact();
        Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(bio, bio.Comp.Container).ContainedEntities, Has.Count.EqualTo(3),
            "vg13 attackby(): a plant bag empties its produce into the biogenerator");
    }

    [Test]
    public async Task ProduceBecomesBiomassAndProducts()
    {
        var bio = await SpawnBiogenerator();
        Assert.That(SEntMan.System<ItemSlotsSystem>().GetItemOrNull(bio.Owner, bio.Comp.BeakerSlot), Is.Not.Null, "it starts with a large beaker");

        float nutriment = 0;
        await Server.WaitPost(() =>
        {
            var container = SEntMan.System<SharedContainerSystem>().GetContainer(bio, bio.Comp.Container);
            for (var i = 0; i < 3; i++)
            {
                var apple = SEntMan.SpawnEntity("VgProduceApple", SEntMan.GetCoordinates(TargetCoords));
                SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(apple, VgGrownSystem.Solution, out _, out var sol);
                nutriment += sol!.GetTotalPrototypeQuantity("Nutriment").Float();
                SEntMan.System<SharedContainerSystem>().Insert(apple, container);
            }
            SEntMan.System<VgBiogeneratorSystem>().Activate(bio, SPlayer);
        });

        Assert.That(bio.Comp.Points, Is.EqualTo(nutriment * 9).Within(0.01f));
        Assert.That(SEntMan.System<VgBiogeneratorSystem>().Processing(bio.Comp));
        await RunTicks(Pair.SecondsToTicks(4));
        Assert.That(SEntMan.System<VgBiogeneratorSystem>().Processing(bio.Comp), Is.False);
        Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(bio, bio.Comp.Container).ContainedEntities, Is.Empty);

        // Plenty for 10 units of E-Z-Nutrient into the beaker, and a sheet of paper.
        await Server.WaitPost(() => bio.Comp.Points = 100);
        await Server.WaitPost(() => Assert.That(SEntMan.System<VgBiogeneratorSystem>().Create(bio, "VgBiogenEz", 1)));
        await RunTicks(Pair.SecondsToTicks(4));
        await Server.WaitPost(() => Assert.That(SEntMan.System<VgBiogeneratorSystem>().Create(bio, "VgBiogenPapersheet", 5)));
        await RunTicks(Pair.SecondsToTicks(4));

        Assert.That(bio.Comp.Points, Is.EqualTo(100 - 10 - 75).Within(0.01f));
        Assert.That(Count("Paper"), Is.EqualTo(5));
        await Server.WaitPost(() =>
        {
            var beaker = SEntMan.System<ItemSlotsSystem>().GetItemOrNull(bio.Owner, bio.Comp.BeakerSlot)!.Value;
            SEntMan.System<SharedSolutionContainerSystem>().TryGetFitsInDispenser(beaker, out _, out var sol);
            Assert.That(sol!.GetTotalPrototypeQuantity("EZNutrient").Float(), Is.EqualTo(10));
        });

        // Too dear: nothing made.
        await Server.WaitPost(() => Assert.That(SEntMan.System<VgBiogeneratorSystem>().Create(bio, "VgBiogenSatchel", 1), Is.False));
        Assert.That(bio.Comp.Menu, Is.EqualTo(VgBiogeneratorMenu.NoPoints));
    }
}
