using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Vines;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Vines;
using Content.Shared.Buckle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 hydroponics/spreading: vines that spread, fruit, snare and get sampled, and the space-vine event.</summary>
public sealed class VgVineTest : InteractionTest
{
    private VgVineSystem Vines => SEntMan.System<VgVineSystem>();

    private int VineCount() => SEntMan.EntityQuery<VgVineComponent>().Count(v => !SEntMan.Deleted(v.Owner));

    private async Task Floor()
    {
        await AddAtmosphere();
        foreach (var offset in new[] { new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, -1), new Vector2(2, 0) })
            await SetTile(Plating, SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(PlayerCoords).Offset(offset)));
    }

    private async Task<Entity<VgVineComponent>> SpawnVine(VgSeedData seed, bool mature = true)
    {
        EntityUid uid = default;
        await Server.WaitPost(() =>
            uid = Vines.SpawnVine(SEntMan.GetCoordinates(TargetCoords), seed, null, startMature: mature));
        Target = SEntMan.GetNetEntity(uid);
        return (uid, SEntMan.GetComponent<VgVineComponent>(uid));
    }

    /// <summary>A full-grown vine ages past its (zero) maturation time on its first ticks.</summary>
    private async Task Age(Entity<VgVineComponent> vine)
    {
        await Server.WaitPost(() => vine.Comp.Age = vine.Comp.MatureTime + 1);
    }

    private VgSeedData Seed(string id = "VgSeedKudzu")
    {
        return ProtoMan.Index<VgSeedPrototype>(id).Seed.Clone();
    }

    [Test]
    public async Task MatureVinesSpreadOntoFreeFloor()
    {
        await Floor();
        var seed = Seed();
        seed.Potency = 100;
        seed.Yield = 14;
        var vine = await SpawnVine(seed);
        Assert.That(vine.Comp.SpreadChance, Is.EqualTo(136f), "40 + triangular_seq(200, 30)");
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 20; i++)
                Vines.Process(vine);
        });
        await RunTicks(1);
        Assert.That(Vines.IsMature(vine.Comp));
        Assert.That(VineCount(), Is.GreaterThan(1), "it grows onto the plating around it");
        Assert.That(VineCount(), Is.LessThanOrEqualTo(4), "but not onto space or the tile it's on");
    }

    [Test]
    public async Task SnaredUntilFreedAndSampledWithWirecutters()
    {
        await Floor();
        var seed = Seed();
        seed.Potency = 0; // prob(clamp(140 - potency, 20, 100)): always gets free
        var vine = await SpawnVine(seed);
        var victim = SEntMan.GetEntity(await Spawn("MobHuman", TargetCoords));
        await Server.WaitPost(() => Vines.Entangle(vine, victim));
        var buckle = SEntMan.GetComponent<BuckleComponent>(victim);
        Assert.That(buckle.BuckledTo, Is.EqualTo(vine.Owner), "the vines wrap around them");

        await Interact();
        Assert.That(buckle.Buckled, Is.False, "you free them");

        await Age(vine);
        await InteractUsing("Wirecutter");
        Assert.That(vine.Comp.Sampled);
        Assert.That(SEntMan.EntityQuery<VgSeedPacketComponent>().Count(), Is.EqualTo(1), "a packet of its line");
        await InteractUsing("Wirecutter");
        Assert.That(SEntMan.EntityQuery<VgSeedPacketComponent>().Count(), Is.EqualTo(1), "sampled recently");
    }

    [Test]
    public async Task FruitIsPickedByHand()
    {
        await Floor();
        var vine = await SpawnVine(Seed("VgSeedGlowshroom"));
        vine.Comp.Harvest = true;
        await Interact();
        Assert.That(vine.Comp.Harvest, Is.False);
        Assert.That(SEntMan.EntityQuery<VgGrownComponent>().Count(), Is.GreaterThan(0));
    }

    [Test]
    public async Task PlantBagPicksAndCollects()
    {
        await Floor();
        var vine = await SpawnVine(Seed("VgSeedGlowshroom"));
        vine.Comp.Harvest = true;
        var bag = SEntMan.GetEntity(await PlaceInHands("PlantBag"));
        await Interact();
        Assert.That(vine.Comp.Harvest, Is.False);
        var stored = SEntMan.GetComponent<Content.Shared.Storage.StorageComponent>(bag).Container.ContainedEntities;
        Assert.That(stored, Is.Not.Empty, "the fruit lands at the picker's feet and goes in the bag");
        Assert.That(stored.All(e => SEntMan.HasComponent<VgGrownComponent>(e)));
    }

    [Test]
    public async Task SpaceVineEventPlantsAFullStrengthPatch()
    {
        await Server.WaitPost(() =>
        {
            var rule = new VgSpaceVineRuleComponent();
            var seed = SEntMan.System<VgSpaceVineRule>().MakeSeed(rule, strength: 100);
            Assert.That(seed.Spread, Is.EqualTo(2));
            Assert.That(seed.Potency, Is.InRange(70, 100));
            Assert.That(seed.Maturation, Is.InRange(2, 6));
            Assert.That(seed.Hematophage && seed.Ligneous && seed.Thorny && seed.Stinging);
            Assert.That(seed.Voracious, Is.EqualTo(2));
            Assert.That(seed.Chems.Single().Reagent, Is.EqualTo("formic_acid"));
        });

        // SS14's kudzu ids are vg13's kudzu now.
        await Floor();
        await SpawnTarget("Kudzu");
        var kudzu = SEntMan.GetComponent<VgVineComponent>(STarget!.Value);
        Assert.That(kudzu.Seed?.SeedName, Is.EqualTo("kudzu"));
    }
}
