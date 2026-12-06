using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.SeedStorage;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Botany.Traits;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Damage.Systems;
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Fluids.Components;
using Content.Shared.Kitchen.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>
/// /vg/station13 botany port, phase 1: plant traits and the seed extractor's storage.
/// </summary>
public sealed class VgBotanyPhase1Test : InteractionTest
{
    private const string Extractor = "SeedExtractor";
    private const string AppleSeeds = "VgSeedsAppleseed";
    private const string GlowshroomSeeds = "VgSeedsGlowshroom";
    private const string Apple = "VgProduceApple";
    private const string Tomato = "FoodTomato";
    private const string TomatoPlant = "TomatoPlants";
    private const string AloePlant = "AloePlants";
    private const string DamageableMob = "VgBotanyTestMob";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: InteractionTestMob
  id: {DamageableMob}
  components:
  - type: Damageable
    damageContainer: Biological
";

    protected override string PlayerPrototype => DamageableMob;

    private async Task<(EntityUid Uid, VgSeedStorageComponent Comp)> SpawnPoweredExtractor()
    {
        await SpawnTarget(Extractor);
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgSeedStorageComponent>(uid));
    }

    [Test]
    public async Task SeedsStackAndDispense()
    {
        var (_, storage) = await SpawnPoweredExtractor();
        Assert.That(storage.Piles, Is.Empty);

        // vg13 piles: one per line. Two apple packets stack, the glowshroom gets its own.
        await InteractUsing(AppleSeeds);
        await InteractUsing(AppleSeeds);
        await InteractUsing(GlowshroomSeeds);

        Assert.That(storage.Piles, Has.Count.EqualTo(2));
        var applePile = storage.Piles.Single(p => p.Key == "apple");
        Assert.That(applePile.Count, Is.EqualTo(2));
        Assert.That(applePile.Name, Is.EqualTo("apple tree"));

        // Glowshrooms glow, which shows in the notes column.
        var glowPile = storage.Piles.Single(p => p.Key == "glowshroom");
        Assert.That(glowPile.Traits, Does.Contain("LUM"));

        await Activate();
        Assert.That(IsUiOpen(VgNanoUiKey.Key));

        // Vend one apple packet, then the rest of the pile.
        await SendBui(VgNanoUiKey.Key, new VgNanoActionMessage("amt", new() { ["key"] = applePile.Key, ["amount"] = "1" }));
        Assert.That(storage.Piles.Single(p => p.Key == applePile.Key).Count, Is.EqualTo(1));

        await SendBui(VgNanoUiKey.Key, new VgNanoActionMessage("amt", new() { ["key"] = applePile.Key, ["amount"] = "0" }));
        Assert.That(storage.Piles.Any(p => p.Key == applePile.Key), Is.False);
        Assert.That(storage.Piles, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ProduceIsSeedified()
    {
        await SpawnPoweredExtractor();
        var before = SEntMan.EntityQuery<VgSeedPacketComponent>().Count();

        await InteractUsing(Apple);
        await RunTicks(1);

        // vg13 seedify(): 1 to 4 packets of the apple line, dropped by the machine.
        var packets = SEntMan.EntityQuery<VgSeedPacketComponent>().ToList();
        Assert.That(packets.Count - before, Is.InRange(1, 4));
        Assert.That(packets.All(p => p.Seed == "VgSeedApple"));
        var apples = SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == Apple && !m.EntityDeleted);
        Assert.That(apples, Is.Zero, "The produce should be used up by extraction");
    }

    /// <summary>
    /// Spawns produce from a plant the same way harvesting does.
    /// </summary>
    private async Task<EntityUid> HarvestProduce(string plantProto)
    {
        EntityUid produce = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var plant = SEntMan.SpawnEntity(plantProto, coords);
            var botany = SEntMan.System<BotanySystem>();
            var before = SEntMan.EntityQuery<ProduceComponent>().Select(p => p.Owner).ToHashSet();
            botany.SpawnProduce((plant, null, null), coords, 1);
            produce = SEntMan.EntityQuery<ProduceComponent>().Select(p => p.Owner).Single(e => !before.Contains(e));
        });
        await RunTicks(1);
        return produce;
    }

    [Test]
    public async Task TraitsCarryIntoProduce()
    {
        var tomato = await HarvestProduce(TomatoPlant);

        // Produce-side behaviour is attached...
        var traits = SEntMan.GetComponent<VgProduceTraitsComponent>(tomato);
        Assert.That(traits.Juicy, Is.EqualTo(VgJuicyMode.Splatter));

        // ...and the trait is cloned into the produce's genetics snapshot, so extracted seeds keep it.
        var produce = SEntMan.GetComponent<ProduceComponent>(tomato);
        Assert.That(produce.PlantData, Is.Not.Null);
        Assert.That(SEntMan.HasComponent<VgPlantTraitJuicyComponent>(produce.PlantData!.Value));
    }

    [Test]
    public async Task ThornyProducePricksBareHands()
    {
        var aloe = await HarvestProduce(AloePlant);
        Assert.That(SEntMan.GetComponent<VgProduceTraitsComponent>(aloe).Thorny);

        // Damage is dealt as an event (bodies store it); the bare test mob has no body, so listen for the event.
        await AssertPostFiresEvent<DamageDealtEvent>(() => HandSys.TryPickupAnyHand(SPlayer, aloe), uid: SPlayer);
        await RunTicks(2);

        // ...and the pricked player drops it.
        Assert.That(HandSys.IsHolding(SPlayer, aloe), Is.False);
    }

    private sealed class DamageDealtListenerSystem : TestListenerSystem<DamageDealtEvent>;

    [Test]
    public async Task JuicyProduceSplattersWhenThrown()
    {
        // Thrown items only "land" with gravity.
        await AddGravity();
        var tomato = await HarvestProduce(TomatoPlant);
        await Pickup(SEntMan.GetNetEntity(tomato));
        Assert.That(HandSys.IsHolding(SPlayer, tomato));

        var thrown = await ThrowItem(TargetCoords, minDistance: 1f);
        Assert.That(thrown, "Throwing the tomato failed");
        await RunTicks(60);

        Assert.That(SEntMan.Deleted(tomato), Is.True, "Juicy produce should splatter when it lands");
        Assert.That(SEntMan.EntityQuery<PuddleComponent>().Any(), Is.True, "Splattered produce should leave a puddle");
    }

    /// <summary>
    /// Puts a plant bag holding <paramref name="count"/> of <paramref name="item"/> in the player's hand.
    /// </summary>
    private async Task<EntityUid> HoldPlantBag(string item, int count)
    {
        var bag = SEntMan.GetEntity(await PlaceInHands("PlantBag"));
        await Server.WaitPost(() =>
        {
            var storage = SEntMan.GetComponent<StorageComponent>(bag);
            var containers = SEntMan.System<SharedContainerSystem>();
            for (var i = 0; i < count; i++)
                containers.Insert(SEntMan.SpawnEntity(item, SEntMan.GetCoordinates(PlayerCoords)), storage.Container);
        });
        await RunTicks(1);
        return bag;
    }

    [Test]
    public async Task PlantBagEmptiesIntoSeedExtractor()
    {
        var (uid, storage) = await SpawnPoweredExtractor();
        var bag = await HoldPlantBag(AppleSeeds, 3);

        // Left click with the bag: dumps after a short do-after.
        await Interact();
        await RunTicks(5);

        Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
        var container = SEntMan.System<SharedContainerSystem>().GetContainer(uid, storage.Container);
        Assert.That(container.ContainedEntities, Has.Count.EqualTo(3));
        Assert.That(storage.Piles.Single().Count, Is.EqualTo(3));
    }

    [Test]
    public async Task PlantBagEmptiesIntoGrinderToTheBrim()
    {
        await SpawnTarget("KitchenReagentGrinder");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        var grinder = SEntMan.GetComponent<ReagentGrinderComponent>(SEntMan.GetEntity(Target!.Value));

        var bag = await HoldPlantBag(Tomato, 20);
        var wClass = 0;
        await Server.WaitPost(() =>
            wClass = SEntMan.System<Content.Shared._VG.Kitchen.VgGrinderSystem>().WClass(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities[0]));
        await Interact();
        await RunTicks(5);

        // vg13: a bag fills the grinder up to a combined w_class of 20; the rest stays in the bag.
        var fits = 20 / wClass;
        Assert.That(grinder.InputContainer.ContainedEntities, Has.Count.EqualTo(fits));
        Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Has.Count.EqualTo(20 - fits));
    }
}
