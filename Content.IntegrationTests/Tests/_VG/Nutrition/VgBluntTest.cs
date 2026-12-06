using System;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Nutrition;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Nutrition;

/// <summary>vg13 ambrosia blunts: paper rolls any produce into a blunt, which burns for vg13's smoketime.</summary>
public sealed class VgBluntTest : InteractionTest
{
    private EntityUid FindBlunt() =>
        SEntMan.EntityQuery<VgBluntComponent>().Select(c => c.Owner).Single();

    private async Task RunSeconds(float seconds)
    {
        var timing = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        await RunTicks((int) MathF.Ceiling(seconds * timing.TickRate));
    }

    private FixedPoint2 Burn(EntityUid uid) =>
        SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(uid).DamageDict
            .TryGetValue("Burn", out var burn) ? burn : FixedPoint2.Zero;

    private FixedPoint2 Volume(EntityUid uid)
    {
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        solutions.TryGetSolution(uid, "smokable", out _, out var solution);
        return solution!.Volume;
    }

    [Test]
    public async Task PaperRollsProduceIntoABlunt()
    {
        await SpawnTarget("VgProduceAmbrosiavulgaris");
        var produce = STarget!.Value;
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        solutions.TryGetSolution(produce, "food", out _, out var food);
        var held = food!.Volume;
        Assert.That(held, Is.GreaterThan(FixedPoint2.Zero));

        // vg13 /obj/item/weapon/paper: a sheet of writing paper ("Paper" alone means the material stack to the helper).
        await Server.WaitPost(() =>
        {
            var paper = SEntMan.SpawnEntity("Paper", SEntMan.GetCoordinates(PlayerCoords));
            HandSys.TryPickupAnyHand(ToServer(Player), paper);
        });
        await RunTicks(2);
        await Interact();
        await RunTicks(2);

        Assert.That(SEntMan.Deleted(produce), "the produce was rolled up");
        var blunt = FindBlunt();
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(blunt).EntityName, Is.EqualTo("ambrosia vulgaris branch blunt"));
        Assert.That(Volume(blunt), Is.EqualTo(held), "it holds what the produce held");
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Null, "the paper went into it");
    }

    [Test]
    public async Task DeusRollsAGodblunt()
    {
        await SpawnTarget("VgProduceAmbrosiavulgarisDeus");
        await InteractUsing("PaperRolling");
        await RunTicks(2);
        var blunt = FindBlunt();
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(blunt).EntityPrototype!.ID, Is.EqualTo("VgBluntDeus"));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(blunt).EntityName, Is.EqualTo("godblunt"));
        Assert.That(Volume(blunt), Is.GreaterThan(FixedPoint2.Zero));
    }

    /// <summary>
    ///     vg13 process(): lit in the mouth it gives a unit a tick to the smoker however little it holds (SS14 would burn
    ///     it out once empty), then leaves a butt and singes the lips.
    /// </summary>
    [Test]
    public async Task BurnsForItsSmoketimeAndSingesTheLips()
    {
        await AddAtmosphere();
        var blunt = await SpawnEntity("VgBlunt", SEntMan.GetCoordinates(PlayerCoords));
        var player = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(blunt, "smokable", out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Bicaridine", FixedPoint2.New(5), out _);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(player, blunt, "mask", force: true));
            SEntMan.System<SmokingSystem>().SetSmokableState(blunt, SmokableState.Lit);
        });
        Assert.That(Volume(blunt), Is.EqualTo(FixedPoint2.New(5)));
        Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(blunt).Time, Is.EqualTo(420));

        // Two vg13 ticks: two units smoked.
        await RunSeconds(4.1f);
        Assert.That(Volume(blunt), Is.EqualTo(FixedPoint2.New(3)));
        Assert.That(SEntMan.GetComponent<SmokableComponent>(blunt).State, Is.EqualTo(SmokableState.Lit));

        // Burning down to nothing doesn't put it out.
        await RunSeconds(8.1f);
        Assert.That(Volume(blunt), Is.EqualTo(FixedPoint2.Zero));
        Assert.That(SEntMan.GetComponent<SmokableComponent>(blunt).State, Is.EqualTo(SmokableState.Lit), "still lit with nothing left");

        var burn = Burn(player);
        await Server.WaitPost(() => SEntMan.GetComponent<VgSmokeTimeComponent>(blunt).Time = 1);
        await RunSeconds(2.1f);
        Assert.That(SEntMan.Deleted(blunt), "it burnt out");
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "VgBluntButt"), "leaving a butt");
        Assert.That(Burn(player),
            Is.GreaterThan(burn), "and singeing the lips");
    }
}
