using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 kitchen.dm /obj/item/weapon/tray: carrying things on it, and spilling them.</summary>
public sealed class VgServingTrayTest : InteractionTest
{
    private VgServingTraySystem Trays => SEntMan.System<VgServingTraySystem>();

    [Test]
    public async Task CarriesUpToTenAndSpillsOnTheFloor()
    {
        await SpawnTarget("VgServingTray");
        var tray = STarget!.Value;

        // Two normal items (5 each) fill it; a third won't fit.
        var first = SEntMan.GetEntity(await PlaceInHands("VgFoodChickenDrumstick"));
        await Interact();
        await RunTicks(5);
        Assert.That(Trays.Carried(tray), Does.Contain(first));
        var weight = Trays.Weight(first);
        Assert.That(weight, Is.GreaterThan(0));

        var spoons = 0;
        while (Trays.Carry(tray) + 1 <= 10)
        {
            await PlaceInHands("VgSpoon");
            await Interact();
            await RunTicks(5);
            spoons++;
            Assert.That(spoons, Is.LessThan(12));
        }
        Assert.That(Trays.Carry(tray), Is.EqualTo(10));

        var extra = SEntMan.GetEntity(await PlaceInHands("VgSpoon"));
        await Interact();
        await RunTicks(5);
        Assert.That(Trays.Carried(tray), Does.Not.Contain(extra), "the tray is carrying too much");
        await Server.WaitPost(() => SEntMan.DeleteEntity(extra));

        // Carried along when picked up.
        await Pickup();
        Assert.That(Trays.Carried(tray), Does.Contain(first));

        // Dropped on the floor, not a table: everything goes everywhere.
        await Drop();
        await RunTicks(Pair.SecondsToTicks(2));
        Assert.That(Trays.Carried(tray), Is.Empty);
        Assert.That(SEntMan.Deleted(first), Is.False);
    }

    [Test]
    public async Task SafeOnATable()
    {
        var table = await SpawnTarget("Table");
        await SpawnTarget("VgServingTray");
        var tray = STarget!.Value;
        var food = SEntMan.GetEntity(await PlaceInHands("VgFoodChickenDrumstick"));
        await Interact();
        await RunTicks(5);
        Assert.That(Trays.Carried(tray), Does.Contain(food));

        // Set down on a table, nothing spills.
        await Pickup();
        await Interact(table, TargetCoords);
        await RunTicks(Pair.SecondsToTicks(2));
        Assert.That(SEntMan.GetComponent<TransformComponent>(tray).ParentUid, Is.Not.EqualTo(SPlayer));
        Assert.That(Trays.Carried(tray), Does.Contain(food));
    }
}

/// <summary>vg13 tray attack(), by a vg13 mob.</summary>
public sealed class VgServingTraySlamTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SlamsForFiveBrute()
    {
        // Barotrauma is brute too, so give the map air.
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        await PlaceInHands("VgServingTray");
        // vg13 melee can miss, so swing until it lands.
        var damage = 0f;
        for (var i = 0; i < 10 && damage == 0; i++)
        {
            await Interact();
            await RunTicks(Pair.SecondsToTicks(1));
            var all = SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(victim).DamageDict;
            damage = all.TryGetValue("Brute", out var brute) ? brute.Float() : 0f;
        }
        Assert.That(damage, Is.EqualTo(5f).Or.EqualTo(3f));
    }
}
