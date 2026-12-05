using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 spaceheater.dm campfires, stoves and fireplaces; the spit; the cosmic grill.</summary>
public sealed class VgCampfireTest : InteractionTest
{
    private VgCampfireSystem Fires => SEntMan.System<VgCampfireSystem>();

    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    private EntityUid? Find(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>()
            .Where(m => m.EntityPrototype?.ID == id && !m.EntityDeleted)
            .Select(m => (EntityUid?) m.Owner)
            .FirstOrDefault();

    private async Task<Entity<VgCampfireComponent>> Campfire(string id = "VgCampfire", bool air = true)
    {
        if (air)
            await AddAtmosphere();
        await SpawnTarget(id);
        var uid = STarget!.Value;
        return (uid, SEntMan.GetComponent<VgCampfireComponent>(uid));
    }

    [Test]
    public async Task WoodGoesInAndComesBack()
    {
        var fire = await Campfire();
        await Server.WaitPost(() => fire.Comp.Fuel = 0);

        var wood = SEntMan.GetEntity(await PlaceInHands("MaterialWoodPlank", 10));
        await Server.WaitPost(() =>
        {
            // vg13: at most 4 planks at a time, 250 each.
            Assert.That(Fires.MaxWood(fire, wood), Is.EqualTo(4));
            Assert.That(Fires.AddWood(fire, wood, SPlayer, 9), Is.EqualTo(4));
        });
        Assert.That(fire.Comp.Fuel, Is.EqualTo(1000f));
        Assert.That(SEntMan.GetComponent<StackComponent>(wood).Count, Is.EqualTo(6));

        await Server.WaitPost(() => SEntMan.DeleteEntity(wood));
        await Server.WaitPost(() => Assert.That(Fires.RecoverWood(fire, SPlayer, 2), Is.EqualTo(2)));
        Assert.That(fire.Comp.Fuel, Is.EqualTo(500f));
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Not.Null, "the planks go in your hand");

        // Scattered, the rest comes back on the floor and the campfire is gone.
        await Server.WaitPost(() => Fires.Scatter(fire, SPlayer));
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(fire.Owner));
    }

    [Test]
    public async Task BurnsHeatingTheAirThenBurnsOut()
    {
        var fire = await Campfire();
        await Server.WaitPost(() =>
        {
            Fires.Light(fire);
            for (var i = 0; i < 5; i++)
                Fires.Process(fire);
        });
        Assert.That(fire.Comp.Lit);
        // The test map's air is a fixed map atmosphere, so only the wood shows the heating: 2 a tick while the air
        // is colder than the fire's target (vg13 heating_power / 20000).
        Assert.That(fire.Comp.Fuel, Is.EqualTo(990f));
        Assert.That(fire.Comp.SetTemperature, Is.EqualTo(35f), "15 + 5 per intensity");

        // It warms anything that asks whether it's hot (cigarettes).
        await Server.WaitPost(() =>
        {
            var hot = new Content.Shared.Temperature.IsHotEvent();
            SEntMan.EventBus.RaiseLocalEvent(fire.Owner, hot);
            Assert.That(hot.IsHot);
        });

        // Out of wood, a campfire burns out into a burnt one, which wood builds up again.
        await Server.WaitPost(() =>
        {
            fire.Comp.Fuel = 1;
            Fires.Process(fire);
        });
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(fire.Owner));
        Assert.That(Count("VgCampfireBurnt"), Is.EqualTo(1));

        var burnt = Find("VgCampfireBurnt")!.Value;
        var wood = SEntMan.GetEntity(await PlaceInHands("MaterialWoodPlank", 2));
        await Server.WaitPost(() => Fires.Rebuild((burnt, SEntMan.GetComponent<VgCampfireBurntComponent>(burnt)), wood, SPlayer, 2));
        await RunTicks(1);
        Assert.That(Count("VgCampfireBurnt"), Is.Zero);
        var rebuilt = Find("VgCampfire");
        Assert.That(rebuilt, Is.Not.Null);
        Assert.That(SEntMan.GetComponent<VgCampfireComponent>(rebuilt!.Value).Fuel, Is.EqualTo(500f));
    }

    [Test]
    public async Task NoOxygenNoFire()
    {
        var fire = await Campfire(air: false);
        await Server.WaitPost(() =>
        {
            Fires.Light(fire);
            Fires.Process(fire);
        });
        // In vacuum it goes out, wood and all.
        Assert.That(fire.Comp.Lit, Is.False);
        Assert.That(SEntMan.Deleted(fire.Owner), Is.False);
    }

    [Test]
    public async Task PanCooksOnlyWhileLit()
    {
        var fire = await Campfire();
        var pan = SEntMan.GetEntity(await PlaceInHands("VgPan"));
        await Server.WaitPost(() =>
        {
            var egg = SEntMan.SpawnEntity("VgFoodEgg", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(SEntMan.System<VgPanSystem>().Add((pan, SEntMan.GetComponent<VgPanComponent>(pan)), egg, null));
            var sol = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(sol.TryGetSolution(pan, "pan", out var soln));
            sol.TryAddReagent(soln!.Value, "TableSalt", 1);
            sol.TryAddReagent(soln.Value, "Blackpepper", 1);
        });

        await Interact();
        Assert.That(SEntMan.GetComponent<VgCooktopComponent>(fire.Owner).Vessel, Is.EqualTo(pan));
        var contents = SEntMan.System<SharedContainerSystem>().GetContainer(pan, "vg_pan").ContainedEntities;

        // Unlit, nothing happens.
        await RunTicks(Pair.SecondsToTicks(11));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(contents[0]).EntityPrototype!.ID, Is.EqualTo("VgFoodEgg"));

        await Server.WaitPost(() => Fires.Light(fire));
        await RunTicks(Pair.SecondsToTicks(11));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(contents[0]).EntityPrototype!.ID, Is.EqualTo("VgFoodFriedegg"));
    }

    [Test]
    public async Task SpitRoastsOverACampfire()
    {
        await AddAtmosphere();
        await SpawnTarget("VgSpit");
        var spit = STarget!.Value;
        var machine = SEntMan.GetComponent<VgCookingMachineComponent>(spit);
        var cooking = SEntMan.System<VgCookingMachineSystem>();
        var tomato = SEntMan.GetEntity(await PlaceInHands("VgProduceTomato"));
        Assert.That(cooking.Validate((spit, machine), tomato), Is.EqualTo("vg-spit-no-campfire"));

        var fireUid = SEntMan.GetEntity(await Spawn("VgCampfire", TargetCoords));
        var fire = (fireUid, SEntMan.GetComponent<VgCampfireComponent>(fireUid));
        Assert.That(cooking.Validate((spit, machine), tomato), Is.EqualTo("vg-spit-not-lit"));

        await Server.WaitPost(() => Fires.Light(fire));
        await Interact();
        Assert.That(machine.Active);
        await RunTicks(Pair.SecondsToTicks(22));
        Assert.That(machine.Active, Is.False);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(tomato).EntityName, Is.EqualTo("rotisserie tomato"));
    }

    [Test]
    public async Task StoveFireplaceAndCosmicGrill()
    {
        // A stove starts empty and dies down rather than burning out.
        var stove = await Campfire("VgStove");
        Assert.That(stove.Comp.Fuel, Is.Zero);
        await Server.WaitPost(() =>
        {
            stove.Comp.Fuel = 100;
            Fires.Light(stove);
            stove.Comp.Fuel = 0;
            Fires.Process(stove);
        });
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(stove.Owner), Is.False);
        Assert.That(stove.Comp.Lit, Is.False);

        // A fireplace hangs a pair of shoes as a stocking.
        await SpawnTarget("VgFireplace");
        var fireplace = STarget!.Value;
        await InteractUsing("ClothingShoesColorBlack");
        var stocking = SEntMan.System<SharedContainerSystem>().GetContainer(fireplace, "vg_stocking");
        Assert.That(stocking.ContainedEntities, Has.Count.EqualTo(1));

        // The cosmic grill cooks only off the station, in space.
        var grill = SEntMan.GetEntity(await Spawn("VgCosmicGrill", TargetCoords));
        Assert.That(Fires.InSpace(grill), Is.False);
        await Server.WaitPost(() =>
        {
            var map = SEntMan.GetComponent<TransformComponent>(grill).MapID;
            SEntMan.System<SharedTransformSystem>().SetMapCoordinates(grill, new MapCoordinates(500, 500, map));
        });
        Assert.That(Fires.InSpace(grill));
    }
}
