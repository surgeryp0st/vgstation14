using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Smoking;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Nutrition;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Content.Shared.Storage;
using Content.Shared.Temperature;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Smoking;

/// <summary>vg13 pipes, dipping cigarettes, the packet to the mouth, and lighting from fire or another cigarette.</summary>
public sealed class VgCigaretteTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private async Task<EntityUid> Hold(string id)
    {
        var item = await SpawnEntity(id, SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() => Assert.That(HandSys.TryPickupAnyHand(SPlayer, item)));
        await RunTicks(1);
        return item;
    }

    private async Task UseOn(EntityUid target)
    {
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>()
            .UserInteraction(SPlayer, SEntMan.GetComponent<TransformComponent>(target).Coordinates, target));
        await RunTicks(1);
    }

    private async Task UseHeld(EntityUid item)
    {
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(SPlayer, item));
        await RunTicks(1);
    }

    private async Task RunSeconds(float seconds)
    {
        var timing = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        await RunTicks((int) MathF.Ceiling(seconds * timing.TickRate));
    }

    private SmokableState Smoke(EntityUid uid) => SEntMan.GetComponent<SmokableComponent>(uid).State;

    private async Task Light(EntityUid uid)
    {
        await Server.WaitPost(() => SEntMan.System<SmokingSystem>().SetSmokableState(uid, SmokableState.Lit));
    }

    private FixedPoint2 Holds(EntityUid uid, string reagent)
    {
        SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, "smokable", out _, out var solution);
        return solution!.GetTotalPrototypeQuantity(reagent);
    }

    /// <summary>
    ///     vg13 /pipe: burns its smoketime giving nothing, goes out leaving ash (and stays a pipe), is refilled in hand,
    ///     and put out in hand while lit.
    /// </summary>
    [Test]
    public async Task APipeBurnsOutToAshAndIsRefilled()
    {
        await AddAtmosphere();
        var pipe = await Hold("VgPipe");
        var time = SEntMan.GetComponent<VgSmokeTimeComponent>(pipe);
        Assert.That(time.MaxTime, Is.EqualTo(200));
        await Light(pipe);
        await Server.WaitPost(() => time.Time = 2);
        await RunSeconds(4.5f);

        Assert.That(SEntMan.Deleted(pipe), Is.False, "a pipe isn't used up");
        Assert.That(Smoke(pipe), Is.EqualTo(SmokableState.Unlit));
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "Ash"), "it left ash");

        await UseHeld(pipe);
        Assert.That(time.Time, Is.EqualTo(200), "refilled");

        await Light(pipe);
        await UseHeld(pipe);
        Assert.That(Smoke(pipe), Is.EqualTo(SmokableState.Unlit), "put out");
    }

    /// <summary>vg13 /cigarette/afterattack(): dipped in a beaker it soaks up what's in it; a lit one in water fizzles.</summary>
    [Test]
    public async Task DippingACigaretteInABeaker()
    {
        await AddAtmosphere();
        var beaker = await SpawnEntity("VgBeaker", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetDrainableSolution(beaker, out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "opium", FixedPoint2.New(30), out _);
        });

        var cig = await Hold("Cigarette");
        await UseOn(beaker);
        Assert.That(Holds(cig, "opium"), Is.EqualTo(FixedPoint2.New(15)), "it fills up to its 20 units");

        await Server.WaitPost(() => SEntMan.DeleteEntity(cig));
        var water = await SpawnEntity("VgBeaker", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetDrainableSolution(water, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(10), out _);
        });
        var lit = await Hold("Cigarette");
        await Light(lit);
        await UseOn(water);
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(lit), "it fizzled out");
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "VgCigButt"), "into a butt");
    }

    /// <summary>vg13 /cigarettes/attack(): a packet aimed at your own mouth puts its last cigarette in it.</summary>
    [Test]
    public async Task APacketPutsACigaretteInYourMouth()
    {
        var pack = await Hold("VgCigPack");
        var count = SEntMan.GetComponent<StorageComponent>(pack).Container.ContainedEntities.Count;
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetZone(SPlayer, "mouth"));
        await UseOn(SPlayer);

        Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(SPlayer, "mask", out var mask));
        Assert.That(SEntMan.HasComponent<VgSmokeTimeComponent>(mask));
        Assert.That(SEntMan.GetComponent<StorageComponent>(pack).Container.ContainedEntities, Has.Count.EqualTo(count - 1));
    }

    /// <summary>vg13 /cigarettes/pass(): once they say yes, the cigarette goes in their mouth.</summary>
    [Test]
    public async Task PassingACigarette()
    {
        var other = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        var pack = await Hold("VgCigPack");
        var cig = SEntMan.GetComponent<StorageComponent>(pack).Container.ContainedEntities.Last();
        await Server.WaitPost(() => SEntMan.System<VgLighterSystem>().PassCigarette(pack, SPlayer, other, cig));
        Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(other, "mask", out var mask) && mask == cig);
    }

    /// <summary>vg13 /cigarette/attack(): an unlit cigarette lights off someone who's on fire.</summary>
    [Test]
    public async Task LightingACigaretteOffSomeoneOnFire()
    {
        await AddAtmosphere();
        var other = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() => SEntMan.System<FlammableSystem>().AdjustFireStacks(other, 5, ignite: true));
        var cig = await Hold("Cigarette");
        await UseOn(other);
        Assert.That(Smoke(cig), Is.EqualTo(SmokableState.Lit));
    }

    /// <summary>vg13 is_hot(): a lit cigarette is hot, and aimed at a mouth lights the cigarette in it.</summary>
    [Test]
    public async Task ALitCigaretteLightsAnother()
    {
        await AddAtmosphere();
        var other = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        var theirs = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(other, theirs, "mask", force: true));
            SEntMan.System<VgCombatSystem>().SetZone(SPlayer, "mouth");
        });
        var mine = await Hold("Cigarette");
        await Light(mine);
        var hot = new IsHotEvent();
        SEntMan.EventBus.RaiseLocalEvent(mine, hot);
        Assert.That(hot.IsHot);

        await UseOn(other);
        Assert.That(Smoke(theirs), Is.EqualTo(SmokableState.Lit));
    }
}
