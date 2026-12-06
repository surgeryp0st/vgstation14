using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 microwave.dm and recipe.dm (VgMicrowaveSystem).</summary>
public sealed class VgMicrowaveTest : InteractionTest
{
    private async Task<Entity<VgMicrowaveComponent>> SpawnMicrowave()
    {
        await SpawnTarget("KitchenMicrowave");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgMicrowaveComponent>(uid));
    }

    private async Task Put(Entity<VgMicrowaveComponent> mw, params string[] ids)
    {
        await Server.WaitPost(() =>
        {
            var container = SEntMan.System<SharedContainerSystem>().GetContainer(mw, mw.Comp.Container);
            foreach (var id in ids)
                SEntMan.System<SharedContainerSystem>().Insert(SEntMan.SpawnEntity(id, SEntMan.GetCoordinates(TargetCoords)), container);
        });
    }

    private async Task Pour(Entity<VgMicrowaveComponent> mw, string reagent, float amount)
    {
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(mw.Owner, mw.Comp.Solution, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(amount), out _);
        });
    }

    private async Task CookAndWait(Entity<VgMicrowaveComponent> mw, float seconds = 11)
    {
        await Server.WaitPost(() => SEntMan.System<VgMicrowaveSystem>().Cook(mw, SPlayer));
        Assert.That(mw.Comp.Operating);
        await RunTicks(Pair.SecondsToTicks(seconds));
        Assert.That(mw.Comp.Operating, Is.False);
    }

    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task RecipesAreValid()
    {
        var protos = Server.ProtoMan;
        foreach (var recipe in protos.EnumeratePrototypes<VgRecipePrototype>())
        {
            Assert.That(protos.HasIndex(recipe.Result), $"{recipe.ID} makes {recipe.Result}, which doesn't exist");
            // Abstract parents are fine: an ingredient matches anything parented on it.
            foreach (var item in recipe.Items)
                Assert.That(protos.TryGetMapping(typeof(EntityPrototype), item, out _), $"{recipe.ID} needs {item}, which doesn't exist");
        }
    }

    [Test]
    public async Task BoiledEgg()
    {
        var mw = await SpawnMicrowave();
        await Put(mw, "VgFoodEgg");
        await Pour(mw, "Water", 5);
        await CookAndWait(mw);

        Assert.That(Count("VgFoodBoiledegg"), Is.EqualTo(1));
        Assert.That(Count("VgFoodEgg"), Is.Zero);
        Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(mw, mw.Comp.Container).ContainedEntities, Is.Empty);
        Assert.That(mw.Comp.Dirty, Is.Zero);
    }

    [Test]
    public async Task IngredientsMatchTheirSubtypes()
    {
        // vg13 istype(): any meat makes a steak.
        var mw = await SpawnMicrowave();
        await Put(mw, "VgFoodMeatAnimal");
        await Pour(mw, "TableSalt", 1);
        await Pour(mw, "Blackpepper", 1);
        await CookAndWait(mw);
        Assert.That(Count("VgFoodMeatsteak"), Is.EqualTo(1));
    }

    [Test]
    public async Task ExtraReagentsBurn()
    {
        // Too much water: no recipe, a burned mess, and a dirtier microwave.
        var mw = await SpawnMicrowave();
        await Server.WaitPost(() => mw.Comp.Dirty = 0);
        await Put(mw, "VgFoodEgg");
        await Pour(mw, "Water", 10);
        await Server.WaitPost(() => SEntMan.System<VgMicrowaveSystem>().Cook(mw, SPlayer));
        await RunTicks(Pair.SecondsToTicks(11));
        Assert.That(Count("VgFoodBadrecipe"), Is.EqualTo(1));
        Assert.That(Count("VgFoodBoiledegg"), Is.Zero);
        Assert.That(mw.Comp.Dirty, Is.Not.Zero);
    }

    [Test]
    public async Task ALoneSnackWarmsUp()
    {
        var mw = await SpawnMicrowave();
        await Put(mw, "VgFoodEgg");
        await CookAndWait(mw);
        var egg = SEntMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityPrototype?.ID == "VgFoodEgg").Owner;
        SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(egg, "food", out _, out var solution);
        Assert.That(solution!.Temperature, Is.GreaterThanOrEqualTo(VgMicrowaveSystem.CookTempReady - 0.01f));
    }

    [Test]
    public async Task SlidersComeOutInPieces()
    {
        var mw = await SpawnMicrowave();
        await Put(mw, "VgFoodMeat", "VgFoodMeat");
        await Pour(mw, "Flour", 10);
        await CookAndWait(mw);
        Assert.That(Count("VgFoodMultispawnerSlider"), Is.Zero);
        Assert.That(Count("VgFoodSlider"), Is.GreaterThan(1));
    }

    [Test]
    public async Task DirtyMicrowavesMuckUp()
    {
        // vg13: a failed cook has max(10, dirty * 5)% to cover it in muck; at 20 dirt that's certain.
        var mw = await SpawnMicrowave();
        await Server.WaitPost(() => mw.Comp.Dirty = 19);
        await Put(mw, "VgFoodEgg", "VgFoodEgg", "VgFoodEgg");
        await Server.WaitPost(() => SEntMan.System<VgMicrowaveSystem>().Cook(mw, SPlayer));
        await RunTicks(Pair.SecondsToTicks(6));
        Assert.That(mw.Comp.Dirty, Is.EqualTo(100));
        Assert.That(Count("VgFoodBadrecipe"), Is.EqualTo(1));

        // Too dirty to cook until cleaned.
        await Server.WaitPost(() => SEntMan.System<VgMicrowaveSystem>().Cook(mw, SPlayer));
        Assert.That(mw.Comp.Operating, Is.False);
    }

    [Test]
    public async Task RollingPinFlattensDough()
    {
        await SpawnTarget("VgFoodDough");
        await InteractUsing("RollingPin");
        Assert.That(Count("VgFoodDough"), Is.Zero);
        Assert.That(Count("VgFoodSliceableFlatdough"), Is.EqualTo(1));
    }

    [Test]
    public async Task KitchenKnivesAreVg13s()
    {
        var knife = await SpawnEntity("KitchenKnife", SEntMan.GetCoordinates(PlayerCoords));
        Assert.That(SEntMan.GetComponent<VgSharpComponent>(knife).Sharpness, Is.EqualTo(1.5f));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(knife).EntityName, Is.EqualTo("kitchen knife"));
    }
}
