using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Bees;
using Content.Shared._VG.Botany.Bees;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 beekeeping: apiaries, queens, pollen and honey, angry and calmed swarms, bug nets.</summary>
public sealed class VgBeeTest : InteractionTest
{
    private VgApiarySystem Apiaries => SEntMan.System<VgApiarySystem>();
    private VgBeeSystem Bees => SEntMan.System<VgBeeSystem>();

    private int Count<T>() where T : IComponent =>
        SEntMan.EntityQuery<T>().Count(c => !SEntMan.Deleted(c.Owner));

    private async Task<Entity<VgApiaryComponent>> SpawnApiary(string id = "VgApiary")
    {
        await AddAtmosphere();
        await SpawnTarget(id);
        var uid = STarget!.Value;
        return (uid, SEntMan.GetComponent<VgApiaryComponent>(uid));
    }

    private FixedPoint2 Honey(EntityUid uid)
    {
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        return solutions.TryGetSolution(uid, "apiary", out _, out var solution) ? solution.Volume : FixedPoint2.Zero;
    }

    [Test]
    public async Task QueenRaisesWorkersOnNutrients()
    {
        var apiary = await SpawnApiary();
        await InteractUsing("VgQueenBeePacket");
        Assert.That(apiary.Comp.QueensInside, Is.EqualTo(1));
        Assert.That(apiary.Comp.Species?.Id, Is.EqualTo("VgBees"));
        Assert.That(apiary.Comp.NutriLevel, Is.EqualTo(15f));

        await Server.WaitPost(() =>
        {
            apiary.Comp.NutriLevel = 100;
            for (var i = 0; i < 5; i++)
                Apiaries.Process(apiary);
        });
        Assert.That(apiary.Comp.WorkersInside, Is.EqualTo(5), "one worker a queen a cycle while fed");

        // BeezEez: ten pellets a unit, an empty packet back.
        await InteractUsing("VgFoodBeezeez");
        Assert.That(apiary.Comp.Beezeez, Is.EqualTo(30f));
    }

    [Test]
    public async Task PollenBecomesHoneyAndCombs()
    {
        var apiary = await SpawnApiary();
        await Server.WaitPost(() =>
        {
            apiary.Comp.NextCycle = TimeSpan.FromDays(1);
            var seed = ProtoMan.Index<VgSeedPrototype>("VgSeedTomato").Seed;
            for (var i = 0; i < 40; i++)
            {
                var bee = VgBee.Make("VgBees", false, apiary.Owner, apiary.Comp);
                bee.Pollens.Add(seed);
                Apiaries.EnterHive(apiary, bee);
            }
        });
        Assert.That(apiary.Comp.WorkersInside, Is.EqualTo(40));
        var honey = Honey(apiary.Owner);
        Assert.That(honey, Is.GreaterThan(FixedPoint2.New(30)), "honey, sugar and the tomatoes' chems");

        // Harvesting by hand angers the bees inside, and leaves combs of what the hive held.
        await Interact();
        var combs = SEntMan.EntityQuery<VgHoneycombComponent>().Count();
        Assert.That(combs, Is.EqualTo(Math.Min((int) (honey.Float() / 12.5f) + 1, 8)));
        Assert.That(Honey(apiary.Owner), Is.LessThan(FixedPoint2.New(1)));
        Assert.That(apiary.Comp.WorkersInside, Is.Zero, "they all came out");
        var swarms = SEntMan.EntityQuery<VgBeeSwarmComponent>().ToList();
        Assert.That(swarms.Sum(s => s.Bees.Count), Is.EqualTo(40));
        Assert.That(swarms.All(s => s.Intent == VgBeeIntent.OutForEnemies && s.Target == SPlayer));
    }

    [Test]
    public async Task AngryBeesStingUntilCalmedThenGetNetted()
    {
        await AddAtmosphere();
        var swarmUid = SEntMan.GetEntity(await Spawn("VgMobBeeSwarmAngry", TargetCoords));
        var swarm = SEntMan.GetComponent<VgBeeSwarmComponent>(swarmUid);
        Assert.That(swarm.Bees, Has.Count.EqualTo(20));
        Assert.That(swarm.PhysicalDamage, Is.EqualTo(10f), "half a brute a bee");

        var victim = SEntMan.GetEntity(await Spawn("MobHuman", PlayerCoords));
        var damageable = SEntMan.System<DamageableSystem>();
        await Server.WaitPost(() =>
        {
            swarm.Target = victim;
            Bees.Life((swarmUid, swarm));
        });
        Assert.That(damageable.GetTotalDamage(victim).Float(), Is.GreaterThan(0f), "stung");

        // Water calms them; calm bugs split into fives.
        await Server.WaitPost(() =>
        {
            var water = ProtoMan.Index<ReagentPrototype>("Water");
            var ev = new ReactionEntityEvent(ReactionMethod.Touch, new ReagentQuantity("Water", 5), water);
            SEntMan.EventBus.RaiseLocalEvent(swarmUid, ref ev);
        });
        Assert.That(swarm.Calmed, Is.EqualTo(7));
        Assert.That(swarm.Intent, Is.Not.EqualTo(VgBeeIntent.OutForEnemies));

        // Chill bugs never get angry, so they're always netted.
        await Server.WaitPost(() =>
        {
            foreach (var other in SEntMan.EntityQuery<VgBeeSwarmComponent>().ToList())
                SEntMan.DeleteEntity(other.Owner);
        });
        var single = SEntMan.GetEntity(await Spawn("VgMobChillBug", TargetCoords));
        await InteractUsing("VgBeeNet");
        Assert.That(SEntMan.Deleted(single));
        var net = SEntMan.EntityQuery<VgBeeNetComponent>().Single();
        Assert.That(net.Caught, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task InsecticideKillsBeesAndAliasesAreVg()
    {
        await AddAtmosphere();
        var uid = SEntMan.GetEntity(await Spawn("MobBee", TargetCoords));
        Assert.That(SEntMan.GetComponent<VgBeeSwarmComponent>(uid).Bees, Has.Count.EqualTo(1), "SS14's bee is vg13's");
        await Server.WaitPost(() =>
        {
            var reagent = ProtoMan.Index<ReagentPrototype>("insecticide");
            var ev = new ReactionEntityEvent(ReactionMethod.Touch, new ReagentQuantity("insecticide", 5), reagent);
            SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
        });
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(uid));
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "VgBeeCorpse"), Is.EqualTo(1));
    }
}
