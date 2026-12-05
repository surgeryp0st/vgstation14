using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Farm;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 farm_animals.dm, egg.dm and eggincubator.dm (VgFarmSystem).</summary>
public sealed class VgFarmTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task FedChickenLaysEggs()
    {
        await AddAtmosphere();
        await SpawnTarget("MobChicken");
        var chicken = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgChickenComponent>(chicken);
        Assert.That(comp.Color, Is.Not.Null, "SS14's chicken id is vg13's chicken, with a body colour");

        await InteractUsing("VgProduceWheat");
        Assert.That(comp.EggsLeft, Is.InRange(1, 4));
        Assert.That(Count("VgProduceWheat"), Is.Zero, "the wheat is eaten");

        comp.LayChance = 1f;
        var eggs = comp.EggsLeft;
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(comp.EggsLeft, Is.LessThan(eggs));
        Assert.That(Count("VgFoodEgg"), Is.GreaterThan(0));

        // Full up at 8 eggs: it won't eat.
        comp.LayChance = 0f;
        comp.EggsLeft = 8;
        await InteractUsing("VgProduceWheat");
        Assert.That(comp.EggsLeft, Is.EqualTo(8));
        Assert.That(Count("VgProduceWheat"), Is.EqualTo(1));
    }

    [Test]
    public async Task FertileEggHatchesAndChickGrowsUp()
    {
        await AddAtmosphere();
        await SpawnTarget("FoodEggChickenFertilized");
        var egg = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgEggComponent>(egg);
        Assert.That(comp.Fertile);
        comp.AmountGrown = 99;
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(SEntMan.Deleted(egg));
        Assert.That(Count("VgMobChick"), Is.EqualTo(1));
        Assert.That(Count("VgTrashEgg"), Is.EqualTo(1));

        var chick = SEntMan.EntityQuery<VgChickComponent>().Single();
        chick.AmountGrown = 99;
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(Count("VgMobChick"), Is.Zero);
        Assert.That(Count("VgMobChicken"), Is.EqualTo(1));
    }

    [Test]
    public async Task PickedUpEggStopsGrowing()
    {
        var egg = SEntMan.GetEntity(await PlaceInHands("VgFoodEggFertile"));
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(SEntMan.GetComponent<VgEggComponent>(egg).Fertile, Is.False);
    }

    [Test]
    public async Task IncubatorHatchesEggs()
    {
        await SpawnTarget("VgEggIncubator");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        var incubator = SEntMan.GetEntity(Target!.Value);

        // Any egg grows in it, fertile or not.
        await InteractUsing("VgFoodEgg");
        var slots = SEntMan.System<SharedContainerSystem>().GetContainer(incubator, "vg_incubator");
        Assert.That(slots.ContainedEntities, Has.Count.EqualTo(1));

        // One slot with vg13's single matter bin.
        await InteractUsing("VgFoodEgg");
        Assert.That(slots.ContainedEntities, Has.Count.EqualTo(1));
        await DeleteHeldEntity();

        SEntMan.GetComponent<VgEggComponent>(slots.ContainedEntities[0]).AmountGrown = 98;
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(slots.ContainedEntities, Is.Empty);
        Assert.That(Count("VgMobChick"), Is.EqualTo(1));
    }

    [Test]
    public async Task EggCracksIntoBeaker()
    {
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm));
        await SpawnTarget("Beaker");
        await InteractUsing("VgFoodEgg");
        Assert.That(Count("VgFoodEgg"), Is.Zero);
        Assert.That(Count("VgTrashEgg"), Is.EqualTo(1));

        var beaker = SEntMan.GetEntity(Target!.Value);
        Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetRefillableSolution(beaker, out _, out var solution));
        Assert.That(solution!.GetTotalPrototypeQuantity("Egg").Float(), Is.EqualTo(4f));
    }

    [Test]
    public async Task CrayonColoursAnEgg()
    {
        await SpawnTarget("VgFoodEgg");
        var egg = SEntMan.GetEntity(Target!.Value);
        await InteractUsing("CrayonBlue");
        var appearance = SEntMan.System<SharedAppearanceSystem>();
        Assert.That(appearance.TryGetData<string>(egg, VgEggVisuals.Color, out var color) && color == "blue");

        await InteractUsing("CrayonBlack");
        Assert.That(appearance.TryGetData<string>(egg, VgEggVisuals.Color, out color) && color == "blue", "black doesn't take");
    }
}

/// <summary>vg13 chicken attack_hand() on grab intent: plucking feathers, which grow back.</summary>
public sealed class VgChickenPluckTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task GrabPlucksFeathersThatRegrow()
    {
        await AddAtmosphere();
        await SpawnTarget("VgMobChicken");
        var chicken = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgChickenComponent>(chicken);
        comp.LayChance = 0f;
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Grab));
        await RunTicks(2);

        var stack = $"VgFeather{char.ToUpper(comp.Color![0])}{comp.Color[1..]}1";
        for (var i = 0; i < 4; i++)
        {
            await Interact();
            await RunTicks(Pair.SecondsToTicks(1));
        }
        Assert.That(comp.Feathers, Is.Zero);
        Assert.That(Count(stack), Is.EqualTo(3), "three feathers, then no more");
        Assert.That(SEntMan.HasComponent<VgGrabbedComponent>(chicken), Is.False, "plucking, not grabbing");

        comp.RegrowTime = System.TimeSpan.FromSeconds(4);
        await RunTicks(Pair.SecondsToTicks(7));
        Assert.That(comp.Feathers, Is.EqualTo(3));
    }
}
