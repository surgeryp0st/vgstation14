using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 reagentgrinder.dm on SS14's grinder: what goes in (by w_class, only what vg13 can refine) and what grinding
///     and juicing make.
/// </summary>
[TestFixture]
[TestOf(typeof(VgGrinderSystem))]
public sealed class VgGrinderTest
{
    [Test]
    public async Task GrindAndJuice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var vg = entMan.System<VgGrinderSystem>();
            var slots = entMan.System<ItemSlotsSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            var uid = entMan.SpawnEntity("KitchenReagentGrinder", map.GridCoords);
            var grinder = new Entity<ReagentGrinderComponent>(uid, entMan.GetComponent<ReagentGrinderComponent>(uid));
            Assert.That(entMan.HasComponent<VgGrinderComponent>(uid));

            // vg13 New(): every grinder starts with a large beaker.
            var beaker = slots.GetItemOrNull(uid, ReagentGrinderComponent.BeakerSlotId)!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(beaker).EntityPrototype?.ID, Is.EqualTo("LargeBeaker"));
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var beakerSoln, out var beakerSolution));

            // Only what vg13 can refine goes in.
            Assert.That(vg.TryInsert(grinder, entMan.SpawnEntity("Wrench", map.GridCoords), null), Is.False, "can't refine a wrench");

            // Sheets: 20 iron each until the beaker is full.
            var steel = entMan.SpawnEntity("SheetSteel10", map.GridCoords);
            Assert.That(vg.TryInsert(grinder, steel, null));
            vg.Grind(grinder, beakerSoln!.Value);
            var max = beakerSolution!.MaxVolume;
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Iron"), Is.EqualTo(max));
            Assert.That(entMan.GetComponent<StackComponent>(steel).Count, Is.EqualTo(10 - max.Int() / 20), "a sheet per 20 units");
            solutions.RemoveAllSolution(beakerSoln.Value);

            // Produce: tomatoes grind into ketchup from their nutriment (x7), and pour the rest of themselves in.
            entMan.DeleteEntity(steel);
            var tomato = entMan.SpawnEntity("FoodTomato", map.GridCoords);
            Assert.That(solutions.TryGetSolution(tomato, "food", out _, out var tomatoFood));
            var nutriment = tomatoFood!.GetTotalPrototypeQuantity("Nutriment");
            Assert.That(nutriment, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(vg.TryInsert(grinder, tomato, null));
            vg.Grind(grinder, beakerSoln.Value);
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Ketchup"), Is.EqualTo(FixedPoint2.New(MathF.Round(nutriment.Float() * 7))));
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Nutriment"), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(entMan.Deleted(tomato) || entMan.IsQueuedForDeletion(tomato), "emptied food goes");
            solutions.RemoveAllSolution(beakerSoln.Value);

            // Grown wheat (vg13's own produce, not SS14's alias of it) grinds into flour: its nutriment x5.
            var wheat = entMan.SpawnEntity("VgProduceWheat", map.GridCoords);
            Assert.That(solutions.TryGetSolution(wheat, "food", out _, out var wheatFood));
            var wheatNutriment = wheatFood!.GetTotalPrototypeQuantity("Nutriment");
            Assert.That(vg.TryInsert(grinder, wheat, null));
            vg.Grind(grinder, beakerSoln.Value);
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Flour"), Is.EqualTo(FixedPoint2.New(MathF.Round(wheatNutriment.Float() * 5))));
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Flour"), Is.GreaterThan(FixedPoint2.Zero));
            solutions.RemoveAllSolution(beakerSoln.Value);

            // Cable gives 10 copper, once.
            var cable = entMan.SpawnEntity("CableApcStack", map.GridCoords);
            Assert.That(vg.TryInsert(grinder, cable, null));
            vg.Grind(grinder, beakerSoln.Value);
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("Copper"), Is.EqualTo(FixedPoint2.New(10)));
            solutions.RemoveAllSolution(beakerSoln.Value);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var vg = entMan.System<VgGrinderSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var slots = entMan.System<ItemSlotsSystem>();

            var uid = entMan.SpawnEntity("KitchenReagentGrinder", map.GridCoords);
            var grinder = new Entity<ReagentGrinderComponent>(uid, entMan.GetComponent<ReagentGrinderComponent>(uid));
            // vg13 New(): every grinder starts with a large beaker.
            var beaker = slots.GetItemOrNull(uid, ReagentGrinderComponent.BeakerSlotId)!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(beaker).EntityPrototype?.ID, Is.EqualTo("LargeBeaker"));
            Assert.That(solutions.TryGetFitsInDispenser(beaker, out var beakerSoln, out var beakerSolution));

            // Juice: 5 for produce without a plant (no potency), the first thing that can't be juiced stops it.
            var apple = entMan.SpawnEntity("FoodApple", map.GridCoords);
            var lemon = entMan.SpawnEntity("FoodLemon", map.GridCoords);
            Assert.That(vg.TryInsert(grinder, apple, null));
            Assert.That(vg.TryInsert(grinder, lemon, null));
            vg.Juice(grinder, beakerSoln!.Value);
            Assert.That(beakerSolution!.GetTotalPrototypeQuantity("JuiceApple"), Is.EqualTo(FixedPoint2.New(5)));
            Assert.That(beakerSolution.GetTotalPrototypeQuantity("JuiceLemon"), Is.EqualTo(FixedPoint2.New(5)));

            // w_class: up to (not reaching) 20 one at a time.
            var count = 0;
            while (vg.TryInsert(grinder, entMan.SpawnEntity("FoodApple", map.GridCoords), null))
            {
                count++;
            }

            Assert.That(vg.Load(grinder), Is.LessThan(20));
            Assert.That(count, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }
}

/// <summary>The grinder's own Grind button runs vg13's grind, after vg13's 6 seconds.</summary>
public sealed class VgGrinderButtonTest : Interaction.InteractionTest
{
    [Test]
    public async Task GrindButton()
    {
        await SpawnTarget("KitchenReagentGrinder");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await InteractUsing("SheetSteel1"); // into the large beaker it starts with

        var grinder = SEntMan.GetComponent<ReagentGrinderComponent>(SEntMan.GetEntity(Target!.Value));
        Assert.That(grinder.InputContainer.ContainedEntities, Has.Count.EqualTo(1));

        await Interact();
        await SendBui(ReagentGrinderUiKey.Key, new ReagentGrinderStartMessage(GrinderProgram.Grind));
        await RunSeconds(5);
        Assert.That(grinder.InputContainer.ContainedEntities, Has.Count.EqualTo(1), "still grinding at 5 s");
        await RunSeconds(2);

        var beaker = SEntMan.System<Content.Shared.Containers.ItemSlots.ItemSlotsSystem>()
            .GetItemOrNull(SEntMan.GetEntity(Target!.Value), ReagentGrinderComponent.BeakerSlotId);
        Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetFitsInDispenser(beaker!.Value, out _, out var solution));
        Assert.That(solution!.GetTotalPrototypeQuantity("Iron"), Is.EqualTo(FixedPoint2.New(20)));
    }
}
