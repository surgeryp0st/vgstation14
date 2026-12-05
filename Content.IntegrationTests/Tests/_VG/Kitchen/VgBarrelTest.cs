using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 reagent_dispenser.dm cauldrons and barrels.</summary>
public sealed class VgBarrelTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private VgBarrelSystem Barrels => SEntMan.System<VgBarrelSystem>();
    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private float Amount(EntityUid uid, string reagent)
    {
        Solutions.TryGetSolution(uid, "cauldron", out _, out var solution);
        return solution!.GetReagentQuantity(new ReagentId(reagent, null)).Float();
    }

    private async Task<Entity<VgBarrelComponent>> Barrel(string id = "VgMetalBarrel", bool air = true)
    {
        if (air)
            await AddAtmosphere();
        await SpawnTarget(id);
        var uid = STarget!.Value;
        return (uid, SEntMan.GetComponent<VgBarrelComponent>(uid));
    }

    private async Task Fill(EntityUid uid, string reagent, float amount)
    {
        await Server.WaitPost(() =>
        {
            Assert.That(Solutions.TryGetSolution(uid, "cauldron", out var soln));
            Solutions.TryAddReagent(soln!.Value, reagent, amount);
        });
    }

    [Test]
    public async Task HelpPoursInOtherIntentsDrawOut()
    {
        await SpawnTarget("VgCauldron");
        var cauldron = STarget!.Value;
        var beaker = SEntMan.GetEntity(await PlaceInHands("Beaker"));
        await Server.WaitPost(() =>
        {
            Solutions.TryGetSolution(beaker, "beaker", out var soln);
            Solutions.TryAddReagent(soln!.Value, "Water", 50);
        });

        // Help intent: the beaker pours in.
        await Interact();
        Assert.That(Amount(cauldron, "Water"), Is.GreaterThan(0));
        var inside = Amount(cauldron, "Water");

        // Harm intent: it draws out instead.
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm));
        await RunTicks(2);
        Assert.That(SEntMan.GetComponent<VgIntentComponent>(SPlayer).Intent, Is.EqualTo(VgIntent.Harm));
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.EqualTo(beaker));
        await Interact();
        Assert.That(Amount(cauldron, "Water"), Is.LessThan(inside));
    }

    [Test]
    public async Task BurnsFuelAndGoesOut()
    {
        var barrel = await Barrel();
        await Server.WaitPost(() => Assert.That(Barrels.StartFire(barrel), Is.False, "no fuel"));
        Assert.That(barrel.Comp.Burning, Is.False);

        await Fill(barrel, "Ethanol", 0.25f);
        var welder = SEntMan.GetEntity(await PlaceInHands("Welder"));
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>().TryActivate(welder, SPlayer));
        await RunTicks(2);
        var hot = new Content.Shared.Temperature.IsHotEvent();
        SEntMan.EventBus.RaiseLocalEvent(welder, hot);
        Assert.That(hot.IsHot, "the welder is lit");
        await Interact();
        Assert.That(barrel.Comp.Burning, "a hot item lights it");

        // Burning, it's a cooktop and uses 0.1 ethanol a tick.
        await Server.WaitPost(() => Barrels.Process(barrel));
        Assert.That(Amount(barrel, "Ethanol"), Is.EqualTo(0.15f).Within(0.01f));
        Assert.That(SEntMan.GetComponent<VgCooktopComponent>(barrel).Temperature, Is.EqualTo(1833.15f));

        await Server.WaitPost(() =>
        {
            Barrels.Process(barrel);
            Barrels.Process(barrel);
            Barrels.Process(barrel);
        });
        Assert.That(barrel.Comp.Burning, Is.False, "it splutters out of fuel");

        // An empty hand snuffs it out.
        await Fill(barrel, "Plasma", 10);
        await Server.WaitPost(() => Assert.That(Barrels.StartFire(barrel)));
        await Server.WaitPost(() => HandSys.TryDrop((SPlayer, Hands)));
        await Interact();
        Assert.That(barrel.Comp.Burning, Is.False);
    }

    [Test]
    public async Task NoOxygenNoFire()
    {
        var barrel = await Barrel(air: false);
        await Fill(barrel, "WeldingFuel", 10);
        await Server.WaitPost(() => Assert.That(Barrels.StartFire(barrel), Is.False));
    }

    [Test]
    public async Task WoodenBarrelsDontBurn()
    {
        var barrel = await Barrel("VgWoodenBarrel");
        await Fill(barrel, "WeldingFuel", 10);
        await Server.WaitPost(() => Assert.That(Barrels.StartFire(barrel), Is.False));
        Assert.That(SEntMan.HasComponent<VgCooktopComponent>(barrel), Is.False);
    }

    [Test]
    public async Task ClimbInAndOutBurning()
    {
        var barrel = await Barrel();
        await Server.WaitPost(() => Assert.That(Barrels.Enter(barrel, SPlayer)));
        var container = SEntMan.System<SharedContainerSystem>().GetContainer(barrel, barrel.Comp.Container);
        Assert.That(container.Contains(SPlayer));

        await Fill(barrel, "Plasma", 10);
        await Server.WaitPost(() =>
        {
            barrel.Comp.Burning = true;
            Barrels.Exit(barrel, SPlayer);
        });
        Assert.That(container.Contains(SPlayer), Is.False);
        Assert.That(SEntMan.GetComponent<Content.Shared.Atmos.Components.FlammableComponent>(SPlayer).OnFire, "climbing out of a burning barrel");

        // Destroyed, whoever's inside comes out.
        await Server.WaitPost(() =>
        {
            barrel.Comp.Burning = false;
            Barrels.Enter(barrel, SPlayer);
            SEntMan.DeleteEntity(barrel);
        });
        Assert.That(SEntMan.Deleted(SPlayer), Is.False);
    }

    [Test]
    public async Task CampfireHeatsACauldron()
    {
        await AddAtmosphere();
        await SpawnTarget("VgCauldron");
        var cauldron = STarget!.Value;
        await Server.WaitPost(() =>
        {
            Solutions.TryGetSolution(cauldron, "cauldron", out var soln);
            Solutions.TryAddReagent(soln!.Value, "Water", 100, out _, 293.15f);
        });
        Solutions.TryGetSolution(cauldron, "cauldron", out _, out var before);
        var start = before!.Temperature;
        var fireUid = SEntMan.GetEntity(await Spawn("VgCampfire", TargetCoords));
        var fires = SEntMan.System<VgCampfireSystem>();
        await Server.WaitPost(() =>
        {
            var fire = (fireUid, SEntMan.GetComponent<VgCampfireComponent>(fireUid));
            fires.Light(fire);
            fires.Process(fire);
        });
        Solutions.TryGetSolution(cauldron, "cauldron", out _, out var solution);
        Assert.That(solution!.Temperature, Is.GreaterThan(start));
    }

    [Test]
    public async Task KickingSpillsIt()
    {
        var barrel = await Barrel("VgWoodenBarrel", air: false);
        await Fill(barrel, "Water", 50);
        var start = SEntMan.GetComponent<TransformComponent>(barrel).WorldPosition;
        await Server.WaitPost(() =>
        {
            var combat = SEntMan.System<VgCombatSystem>();
            combat.SetIntent(SPlayer, VgIntent.Harm);
            combat.ToggleAttackType(SPlayer, VgAttackType.Kick);
        });
        await RunTicks(5);
        await Interact();
        await RunTicks(Pair.SecondsToTicks(1));
        Assert.That(Amount(barrel, "Water"), Is.Zero, "the barrel spills");
        Assert.That(SEntMan.GetComponent<TransformComponent>(barrel).WorldPosition, Is.Not.EqualTo(start), "knocked away");
    }
}

