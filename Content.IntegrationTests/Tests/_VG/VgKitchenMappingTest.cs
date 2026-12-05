using System.Linq;
using Content.Server._VG.Kitchen;
using Content.Server._VG.Storage;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>What Box's kitchen and hydroponics need to play as vg13's: closets, trays, the recipe book, flour.</summary>
[TestFixture]
public sealed class VgKitchenMappingTest
{
    [Test]
    public async Task ClosetTakesWhatLiesUnderIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var closet = entMan.SpawnEntity("VgClosetAcloset", map.GridCoords);
            var meat = entMan.SpawnEntity("VgFoodMeat", map.GridCoords);
            Assert.That(entMan.HasComponent<Content.Shared._VG.Storage.VgTakeContentsComponent>(closet));
            entMan.System<VgTakeContentsSystem>().TakeContents(closet);
            Assert.That(entMan.GetComponent<EntityStorageComponent>(closet).Contents.Contains(meat),
                "the meat lying under the closed closet went in");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TraysStartWateredAndFed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            foreach (var proto in new[] { "HydroponicsTrayEmpty", "HydroponicsTray" })
            {
                var tray = entMan.GetComponent<VgHydroTrayComponent>(entMan.SpawnEntity(proto, map.GridCoords));
                Assert.That(tray.WaterLevel, Is.EqualTo(100), proto);
                Assert.That(tray.NutrientLevel, Is.EqualTo(100), proto);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RecipeBookListsTheRecipes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var book = entMan.SpawnEntity("VgBookChefRecipes", map.GridCoords);
            var content = entMan.GetComponent<PaperComponent>(book).Content;
            Assert.That(content, Does.Contain("[bold]Meat steak[/bold]"));
            Assert.That(content, Does.Contain("Meat steak[/bold]: meat, 1u table salt"), "the steak's salt and pepper are listed");
            Assert.That(content.Split('\n').Length, Is.GreaterThan(400));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FlourSackOnAnEggMakesDough()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var flour = entMan.SpawnEntity("VgCondimentFlour", map.GridCoords);
            var egg = entMan.SpawnEntity("VgFoodEgg", map.GridCoords);
            var ev = new InteractUsingEvent(user, flour, egg, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(egg, ev);
            Assert.That(ev.Handled);
            Assert.That(entMan.AllEntities<MetaDataComponent>().Any(e => e.Comp.EntityPrototype?.ID == "VgFoodDough"));
            Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetDrainableSolution(flour, out _, out var solution) ||
                entMan.System<SharedSolutionContainerSystem>().TryGetRefillableSolution(flour, out _, out solution));
            Assert.That(solution!.GetTotalPrototypeQuantity("Flour").Float(), Is.EqualTo(45).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }
}
