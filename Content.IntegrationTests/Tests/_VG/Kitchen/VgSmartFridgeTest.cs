using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen.SmartFridge;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 smartfridge.dm: what each fridge takes, piles, vending, access, the minifridge's space, cooling.</summary>
public sealed class VgSmartFridgeTest : InteractionTest
{
    private VgSmartFridgeSystem Fridges => SEntMan.System<VgSmartFridgeSystem>();

    private async Task<Entity<VgSmartFridgeComponent>> Fridge(string id)
    {
        await SpawnTarget(id);
        var uid = STarget!.Value;
        await Server.WaitPost(() => SEntMan.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, false));
        await RunTicks(1);
        return (uid, SEntMan.GetComponent<VgSmartFridgeComponent>(uid));
    }

    private IReadOnlyList<EntityUid> Contents(Entity<VgSmartFridgeComponent> fridge) =>
        SEntMan.System<SharedContainerSystem>().GetContainer(fridge, fridge.Comp.Container).ContainedEntities;

    /// <summary>A playtest bug: the window shut as soon as it opened. Box's SmartFridge (the chemistry one) and botany's.</summary>
    /// <summary>
    ///     A playtest bug: the window shut as soon as it opened. Box maps its fridges into counter gaps, on the tile of a
    ///     glass firelock, and a shut firelock failed SS14's UI range check (the click itself ignores what's on the
    ///     target's tile). A NanoUI window only checks the distance there and keeps vg13's view rules.
    /// </summary>
    [TestCase("SmartFridge", null)]
    [TestCase("VgSmartFridge", null)]
    [TestCase("SmartFridge", "FirelockGlass")]
    [TestCase("VgSmartFridge", "Windoor")]
    public async Task WindowStaysOpen(string id, string? sharing)
    {
        var fridge = await Fridge(id);
        if (sharing != null)
        {
            await Server.WaitPost(() =>
            {
                var xform = SEntMan.GetComponent<TransformComponent>(fridge);
                var door = SEntMan.SpawnEntity(sharing, xform.Coordinates);
                SEntMan.System<Content.Shared.Doors.Systems.SharedDoorSystem>().TryClose(door);
            });
            await RunTicks(5);
        }
        await Interact();
        await RunTicks(60);
        Assert.That(IsUiOpen(Content.Shared._VG.NanoUI.VgNanoUiKey.Key), "the window is still open");
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<Robust.Client.GameObjects.UserInterfaceSystem>();
            Assert.That(ui.TryGetOpenUi<Content.Client._VG.NanoUI.VgNanoBoundUserInterface>(ToClient(STarget!.Value),
                Content.Shared._VG.NanoUI.VgNanoUiKey.Key, out var bui), "the client has it open");
            Assert.That(bui!.Window?.IsOpen, Is.True, "with its window up");
        });
    }

    [Test]
    public async Task TakesWhatItAcceptsInPilesAndVends()
    {
        var fridge = await Fridge("VgSmartFridge");
        await InteractUsing("VgProduceTomato");
        await InteractUsing("VgProduceTomato");
        Assert.That(Contents(fridge), Has.Count.EqualTo(2));
        Assert.That(fridge.Comp.Piles, Has.Count.EqualTo(1));
        Assert.That(fridge.Comp.Piles[0].Amount, Is.EqualTo(2));
        Assert.That(fridge.Comp.Piles[0].Shelf, Is.EqualTo(2));

        // It smartly refuses what it doesn't take.
        await InteractUsing("Crowbar");
        Assert.That(Contents(fridge), Has.Count.EqualTo(2));
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Not.Null);

        var name = fridge.Comp.Piles[0].Name;
        await Server.WaitPost(() => Assert.That(Fridges.Vend(fridge, name, 25), Is.EqualTo(2)));
        Assert.That(Contents(fridge), Is.Empty);
        Assert.That(fridge.Comp.Piles, Is.Empty);
        Assert.That(fridge.Comp.Total, Is.Zero);
    }

    [Test]
    public async Task MedbayNeedsAccessUnlessEmagged()
    {
        var fridge = await Fridge("VgSmartFridgeMedbay");
        await InteractUsing("Beaker");
        Assert.That(Contents(fridge), Is.Empty, "the test player has no medical access");

        await Server.WaitPost(() => fridge.Comp.Emagged = true);
        await InteractUsing("Beaker");
        Assert.That(Contents(fridge), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task MinifridgeHoldsElevenWClassPerMatterBin()
    {
        var fridge = await Fridge("VgMinifridge");
        // vg13: 11 times its two basic matter bins' ratings.
        Assert.That(fridge.Comp.MaxContained, Is.EqualTo(22));
        await Server.WaitPost(() => fridge.Comp.Total = 22);
        // Full: even a beaker (vg13 W_CLASS_TINY, 1) doesn't fit.
        await InteractUsing("Beaker");
        Assert.That(Contents(fridge), Is.Empty);
        Assert.That(fridge.Comp.Total, Is.EqualTo(22));
    }

    [Test]
    public async Task CondimentsComeStockedAndChemistryTakesAnyContainer()
    {
        var fridge = await Fridge("VgSmartFridgeCondiments");
        Assert.That(Contents(fridge), Has.Count.EqualTo(27));
        Assert.That(fridge.Comp.Piles, Has.Count.EqualTo(9));
        Assert.That(fridge.Comp.Piles.All(p => p.Amount == 3));

        await Server.WaitPost(() => SEntMan.DeleteEntity(fridge));
        var chem = await Fridge("VgSmartFridgeChemistry");
        await InteractUsing("Beaker");
        await InteractUsing("VgFoodEgg");
        Assert.That(Contents(chem), Has.Count.EqualTo(2));

        // The SS14 ids are the vg13 fridges.
        await SpawnTarget("SmartFridge");
        Assert.That(SEntMan.HasComponent<VgSmartFridgeComponent>(STarget!.Value));
    }

    [Test]
    public async Task KeepsItCold()
    {
        var fridge = await Fridge("VgSmartFridge");
        var beaker = SEntMan.GetEntity(await PlaceInHands("Beaker"));
        var sol = SEntMan.System<SharedSolutionContainerSystem>();
        await Server.WaitPost(() =>
        {
            Assert.That(sol.TryGetSolution(beaker, "beaker", out var soln));
            sol.TryAddReagent(soln!.Value, "Water", 50, out _, 300);
        });
        await Interact();
        Assert.That(Contents(fridge), Has.Count.EqualTo(1));

        await RunTicks(Pair.SecondsToTicks(9));
        sol.TryGetSolution(beaker, "beaker", out _, out var solution);
        Assert.That(solution!.Temperature, Is.LessThan(300f));
        Assert.That(solution.Temperature, Is.GreaterThanOrEqualTo(277.15f - 0.01f));
    }
}
