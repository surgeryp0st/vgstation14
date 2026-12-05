using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Placeable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 bunsen_burner.dm.</summary>
public sealed class VgBunsenBurnerTest : InteractionTest
{
    private VgBunsenBurnerSystem Burners => SEntMan.System<VgBunsenBurnerSystem>();
    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private float Fuel(EntityUid burner, string reagent) =>
        Solutions.TryGetSolution(burner, "fuel", out _, out var solution)
            ? solution.GetReagentQuantity(new ReagentId(reagent, null)).Float()
            : 0;

    private async Task<Entity<VgBunsenBurnerComponent>> Burner(string id = "VgBunsenBurner", bool air = true)
    {
        if (air)
            await AddAtmosphere();
        await SpawnTarget(id);
        var uid = STarget!.Value;
        return (uid, SEntMan.GetComponent<VgBunsenBurnerComponent>(uid));
    }

    [Test]
    public async Task FuelPortThenHeatsTheBeakerOnIt()
    {
        var burner = await Burner();
        var beaker = SEntMan.GetEntity(await PlaceInHands("Beaker"));
        await Server.WaitPost(() =>
        {
            Assert.That(Solutions.TryGetSolution(beaker, "beaker", out var soln));
            Solutions.TryAddReagent(soln!.Value, "glycerol", 20);
        });

        // Shut, the port takes nothing.
        await Server.WaitPost(() => Burners.ToggleFuelPort(burner, SPlayer));
        Assert.That(burner.Comp.State, Is.EqualTo(VgBunsenState.Open));
        await Interact();
        Assert.That(Fuel(burner, "glycerol"), Is.EqualTo(10));

        // Lit with the port open, it refuses.
        await Server.WaitPost(() => Burners.Toggle(burner, SPlayer));
        Assert.That(burner.Comp.State, Is.EqualTo(VgBunsenState.Open));
        await Server.WaitPost(() => Burners.ToggleFuelPort(burner, SPlayer));

        // Water in a beaker put on it heats.
        await Server.WaitPost(() => SEntMan.DeleteEntity(beaker));
        await InteractUsing("Beaker");
        await RunTicks(5);
        var placed = SEntMan.GetComponent<ItemPlacerComponent>(burner).PlacedEntities;
        Assert.That(placed, Has.Count.EqualTo(1));
        var water = placed.First();
        await Server.WaitPost(() =>
        {
            Assert.That(Solutions.TryGetSolution(water, "beaker", out var soln));
            Solutions.TryAddReagent(soln!.Value, "Water", 30);
        });

        float before = 0, after = 0;
        await Server.WaitPost(() =>
        {
            Solutions.TryGetSolution(water, "beaker", out _, out var solution);
            before = solution!.Temperature;
            Burners.Toggle(burner, SPlayer);
            Burners.Process(burner);
            after = solution.Temperature;
        });
        Assert.That(burner.Comp.State, Is.EqualTo(VgBunsenState.On));
        Assert.That(after, Is.GreaterThan(before));
        Assert.That(Fuel(burner, "glycerol"), Is.EqualTo(9.95f).Within(0.001f));
        Assert.That(SEntMan.GetComponent<VgCooktopComponent>(burner).Temperature, Is.EqualTo(1833.15f));
    }

    [Test]
    public async Task GoesOutWithoutFuelOrOxygen()
    {
        var burner = await Burner();
        await Server.WaitPost(() =>
        {
            Burners.Toggle(burner, SPlayer);
            Burners.Process(burner);
        });
        Assert.That(burner.Comp.State, Is.EqualTo(VgBunsenState.Off), "no fuel");
        await Server.WaitPost(() =>
        {
            var cook = new VgCooktopCanCookEvent();
            SEntMan.EventBus.RaiseLocalEvent(burner.Owner, ref cook);
            Assert.That(cook.Cancelled, "unlit, a pan doesn't cook");
        });
    }

    [Test]
    public async Task NoOxygenNoFlame()
    {
        // The test map is vacuum unless given air.
        var vacuum = await Burner("VgBunsenBurnerFilled", air: false);
        await Server.WaitPost(() =>
        {
            Burners.Toggle(vacuum, SPlayer);
            Burners.Process(vacuum);
        });
        Assert.That(vacuum.Comp.State, Is.EqualTo(VgBunsenState.Off), "no oxygen");
        Assert.That(Fuel(vacuum, "glycerol"), Is.EqualTo(250));
    }

    [Test]
    public async Task RefillsFromAFuelTankAndMappedCoffee()
    {
        var burner = await Burner();
        await Spawn("WeldingFuelTankFull", SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(new System.Numerics.Vector2(1, 0))));
        await Server.WaitPost(() =>
        {
            Burners.Toggle(burner, SPlayer);
            Burners.Process(burner);
        });
        Assert.That(burner.Comp.State, Is.EqualTo(VgBunsenState.On));
        Assert.That(Fuel(burner, "WeldingFuel"), Is.EqualTo(4.9f).Within(0.001f));

        // The mapped one is a spawner: a burner with a mug of coffee on it.
        var at = SEntMan.GetCoordinates(TargetCoords).Offset(new System.Numerics.Vector2(0, 2));
        await Server.WaitPost(() => SEntMan.SpawnEntity("VgBunsenBurnerMapped", at));
        await RunTicks(5);
        var mapped = SEntMan.EntityQuery<VgBunsenBurnerComponent>().Select(c => c.Owner).Single(u => u != burner.Owner);
        var placed = SEntMan.GetComponent<ItemPlacerComponent>(mapped).PlacedEntities;
        Assert.That(placed, Has.Count.EqualTo(1));
        Assert.That(Solutions.TryGetSolution(placed.First(), "drink", out _, out var coffee));
        Assert.That(coffee!.GetReagentQuantity(new ReagentId("Coffee", null)).Float(), Is.EqualTo(30));
    }
}
