using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Religion;
using Content.Shared._VG.Religion;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Religion;

/// <summary>vg13 incense: sticks breathing their fragrance, the oil container, the thurible; holy salts and LST.</summary>
public sealed class VgIncenseTest : InteractionTest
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

    private FixedPoint2 InBlood(string reagent)
    {
        var blood = SEntMan.GetComponent<BloodstreamComponent>(SPlayer).BloodSolution;
        return blood?.Comp.Solution.GetTotalPrototypeQuantity(reagent) ?? FixedPoint2.Zero;
    }

    /// <summary>A lit stick of opium incense in hand breathes its fragrance into whoever holds it.</summary>
    [Test]
    public async Task ALitStickBreathesItsFragrance()
    {
        await AddAtmosphere();
        var stick = await Hold("VgIncenseStickPoppies");
        var comp = SEntMan.GetComponent<VgIncenseStickComponent>(stick);
        await Server.WaitPost(() => SEntMan.System<VgIncenseSystem>().Light((stick, comp)));
        Assert.That(comp.Lit);
        await RunSeconds(5.5f);

        Assert.That(comp.Combustible, Is.EqualTo(1195));
        Assert.That(comp.Breathed, Does.Contain(SPlayer));
        Assert.That(InBlood("poppies"), Is.GreaterThan(FixedPoint2.Zero), "opium incense breathed in");

        // Put out in hand, and it can't be lit again until its burn loop ends.
        await UseHeld(stick);
        Assert.That(comp.Lit, Is.False);
        await Server.WaitPost(() => SEntMan.System<VgIncenseSystem>().Light((stick, comp)));
        Assert.That(comp.Lit, Is.False, "recently put out");
    }

    /// <summary>A gas mask keeps the incense out.</summary>
    [Test]
    public async Task AGasMaskKeepsItOut()
    {
        await AddAtmosphere();
        var mask = await SpawnEntity("VgMaskGas", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() => Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, mask, "mask", force: true)));
        var stick = await Hold("VgIncenseStickPoppies");
        var comp = SEntMan.GetComponent<VgIncenseStickComponent>(stick);
        await Server.WaitPost(() => SEntMan.System<VgIncenseSystem>().Light((stick, comp)));
        await RunSeconds(5.5f);

        Assert.That(InBlood("poppies"), Is.EqualTo(FixedPoint2.Zero));
    }

    /// <summary>A stick that burns down leaves ash.</summary>
    [Test]
    public async Task ABurntStickLeavesAsh()
    {
        await AddAtmosphere();
        var stick = await SpawnEntity("VgIncenseStickSunflowers", SEntMan.GetCoordinates(TargetCoords));
        var comp = SEntMan.GetComponent<VgIncenseStickComponent>(stick);
        await Server.WaitPost(() =>
        {
            comp.Combustible = 5;
            SEntMan.System<VgIncenseSystem>().Light((stick, comp));
        });
        await RunSeconds(5.5f);

        Assert.That(SEntMan.Deleted(stick));
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "Ash"));
    }

    /// <summary>A poppy blended into the oil container scents it; a stick dipped in it takes the scent.</summary>
    [Test]
    public async Task TheOilContainerScentsSticks()
    {
        var oilbox = await SpawnEntity("VgIncenseOilbox", SEntMan.GetCoordinates(TargetCoords));
        var poppy = await Hold("VgProducePoppy");
        await UseOn(oilbox);
        Assert.That(SEntMan.Deleted(poppy));
        Assert.That(SEntMan.GetComponent<VgIncenseOilboxComponent>(oilbox).Fragrance?.Id, Is.EqualTo("poppies"));

        var stick = await Hold("VgIncenseStick");
        await UseOn(oilbox);
        Assert.That(SEntMan.GetComponent<VgIncenseStickComponent>(stick).Fragrance?.Id, Is.EqualTo("poppies"));
    }

    /// <summary>The thurible takes a stick, lights it with its built-in lighter, and gives it back put out.</summary>
    [Test]
    public async Task TheThuribleLightsItsStick()
    {
        await AddAtmosphere();
        var thurible = await SpawnEntity("VgThurible", SEntMan.GetCoordinates(TargetCoords));
        var stick = await Hold("VgIncenseStickHarebells");
        await UseOn(thurible);
        await Server.WaitPost(() => Assert.That(HandSys.TryPickupAnyHand(SPlayer, thurible)));
        await RunTicks(1);
        var containers = SEntMan.System<SharedContainerSystem>();
        Assert.That(containers.TryGetContainingContainer(stick, out var container) && container.Owner == thurible);

        await UseHeld(thurible);
        var comp = SEntMan.GetComponent<VgIncenseStickComponent>(stick);
        Assert.That(comp.Lit);
        await RunSeconds(5.5f);
        Assert.That(comp.Combustible, Is.EqualTo(1197), "burns slower in a thurible");

        await UseHeld(thurible);
        Assert.That(comp.Lit, Is.False);
        Assert.That(HandSys.IsHolding(SPlayer, stick));
    }

    /// <summary>vg13 holy salts: salt with a holy water catalyst; 10 units on the floor leave holy salts.</summary>
    [Test]
    public async Task HolySaltsAndTungstate()
    {
        var beaker = await SpawnEntity("VgBeaker", SEntMan.GetCoordinates(TargetCoords));
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        await Server.WaitPost(() =>
        {
            Assert.That(solutions.TryGetDrainableSolution(beaker, out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "Holywater", 5, out _);
            solutions.TryAddReagent(soln.Value, "TableSalt", 10, out _);
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("holysalts"), Is.EqualTo(FixedPoint2.New(10)));
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("Holywater"), Is.EqualTo(FixedPoint2.New(5)));

            solutions.RemoveAllSolution(soln.Value);
            solutions.TryAddReagent(soln.Value, "Lithium", 1, out _);
            solutions.TryAddReagent(soln.Value, "Sodium", 2, out _);
            solutions.TryAddReagent(soln.Value, "tungsten", 1, out _);
            solutions.TryAddReagent(soln.Value, "Oxygen", 4, out _);
            Assert.That(soln.Value.Comp.Solution.GetTotalPrototypeQuantity("lithiumsodiumtungstate"), Is.EqualTo(FixedPoint2.New(8)));
        });
    }
}
