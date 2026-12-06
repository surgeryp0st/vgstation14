using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Nutrition;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 dipping (snacks.dm afterattack(), food.dm dipping_sauce, chipbasket).</summary>
public sealed class VgDippingTest : InteractionTest
{
    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private float Quantity(EntityUid uid, string reagent) =>
        Solutions.TryGetSolution(uid, "food", out _, out var solution)
            ? solution.GetReagentQuantity(new ReagentId(reagent, null)).Float()
            : 0;

    [Test]
    public async Task SauceCoatsASnackOnce()
    {
        await SpawnTarget("VgDippingSauceQueso");
        var queso = STarget!.Value;
        var chip = SEntMan.GetEntity(await PlaceInHands("VgFoodTortillachip"));
        Assert.That(Quantity(queso, "dippingsauce"), Is.EqualTo(30));

        await Interact();
        Assert.That(Quantity(queso, "dippingsauce"), Is.EqualTo(27));
        Assert.That(Quantity(chip, "dippingsauce"), Is.EqualTo(3));
        Assert.That(Quantity(queso, "dippingsauce"), Is.EqualTo(27));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(chip).EntityDescription, Is.EqualTo("A particularly delicious morsel!"));

        // Already dipped: nothing more.
        await Interact();
        Assert.That(Quantity(chip, "dippingsauce"), Is.EqualTo(3));
        Assert.That(Quantity(queso, "dippingsauce"), Is.EqualTo(27));
    }

    [Test]
    public async Task DippableSnackTakesAUnitForTheNextBite()
    {
        await SpawnTarget("Beaker");
        var beaker = STarget!.Value;
        await Server.WaitPost(() =>
        {
            Assert.That(Solutions.TryGetSolution(beaker, "beaker", out var soln));
            Solutions.TryAddReagent(soln!.Value, "Water", 10);
        });
        var cookie = SEntMan.GetEntity(await PlaceInHands("VgFoodPAIcookie"));

        await Interact();
        var dip = SEntMan.GetComponent<VgDipComponent>(cookie);
        Assert.That(dip.Dip.Volume.Float(), Is.EqualTo(1));

        // A second dip waits for a bite.
        await Interact();
        Assert.That(dip.Dip.Volume.Float(), Is.EqualTo(1));

        // The bite takes the dip with it.
        await Server.WaitPost(() =>
        {
            var split = new Solution("Nutriment", 1);
            var ev = new IngestedEvent(SPlayer, SPlayer, split, false, false);
            SEntMan.EventBus.RaiseLocalEvent(cookie, ref ev);
            Assert.That(split.GetReagentQuantity(new ReagentId("Water", null)).Float(), Is.EqualTo(1));
        });
        Assert.That(dip.Dip.Volume.Float(), Is.Zero);
    }

    [Test]
    public async Task ChipBasket()
    {
        await SpawnTarget("VgChipBasket");
        var basket = STarget!.Value;
        var chips = SEntMan.System<SharedContainerSystem>().GetContainer(basket, "vg_chips");
        Assert.That(chips.ContainedEntities, Has.Count.EqualTo(10));

        await Interact();
        Assert.That(chips.ContainedEntities, Has.Count.EqualTo(9));
        var held = HandSys.GetActiveItem((ToServer(Player), Hands));
        Assert.That(held, Is.Not.Null);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype!.ID, Is.EqualTo("VgFoodTortillachip"));

        // It goes back in.
        await Interact();
        Assert.That(chips.ContainedEntities, Has.Count.EqualTo(10));
    }
}
