using System;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Robust.Shared.Prototypes;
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
    // A smoker with a bloodstream, intents and a face.
    protected override string PlayerPrototype => "MobHuman";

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

    private FixedPoint2 Damage(EntityUid uid, string type) =>
        SEntMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.TryGetValue(type, out var dmg) ? dmg : FixedPoint2.Zero;

    private FixedPoint2 InBlood(EntityUid uid, string reagent)
    {
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var blood = SEntMan.GetComponent<BloodstreamComponent>(uid);
        solutions.TryGetSolution(uid, blood.BloodSolutionName, out _, out var solution);
        return solution!.GetTotalPrototypeQuantity(reagent);
    }

    /// <summary>Hold a lit blunt holding 5u of opium (vg13 bicaridine) in the player's hand.</summary>
    private async Task<EntityUid> HoldLitBlunt(string reagent = "opium")
    {
        await AddAtmosphere();
        var blunt = await SpawnEntity("VgBlunt", SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(blunt, "smokable", out var soln, out _);
            solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(5), out _);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, blunt));
            SEntMan.System<SmokingSystem>().SetSmokableState(blunt, SmokableState.Lit);
        });
        await RunTicks(2);
        return blunt;
    }

    private async Task UseBluntInHand(EntityUid blunt)
    {
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(SPlayer, blunt));
    }

    /// <summary>
    ///     vg13 attack_self(): using a lit blunt in hand takes a drag, a 2 s do_after that gives you one unit of what it
    ///     holds, as smoking it in your mouth does each tick.
    /// </summary>
    [Test]
    public async Task UsingItInHandTakesADrag()
    {
        var blunt = await HoldLitBlunt();
        var before = Volume(blunt);
        await UseBluntInHand(blunt);
        Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(blunt).Dragger, Is.EqualTo(SPlayer), "taking a drag");
        await RunSeconds(2.3f);

        Assert.That(SEntMan.GetComponent<VgSmokeTimeComponent>(blunt).Dragger, Is.Null, "the drag is over");
        // One unit inhaled, and at most one tick's 0.2 burnt away besides.
        Assert.That(before - Volume(blunt), Is.InRange(FixedPoint2.New(1), FixedPoint2.New(1.21f)));
        Assert.That(InBlood(SPlayer, "opium"), Is.GreaterThan(FixedPoint2.Zero), "the opium went into the smoker");

        // Just holding it lit, it only burns away.
        before = Volume(blunt);
        await RunSeconds(4.1f);
        Assert.That(before - Volume(blunt), Is.InRange(FixedPoint2.New(0.2f), FixedPoint2.New(0.41f)));
    }

    /// <summary>vg13 attack_self() on disarm or harm intent: "calmly drops and treads on the blunt, putting it out."</summary>
    [Test]
    public async Task HarmIntentTreadsItOut()
    {
        var blunt = await HoldLitBlunt();
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm));
        await UseBluntInHand(blunt);
        await RunTicks(2);
        Assert.That(SEntMan.Deleted(blunt), "put out");
        Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityPrototype?.ID == "VgBluntButt"), "leaving a butt");
    }

    /// <summary>
    ///     The whole chain: an ambrosia vulgaris rolled into a blunt and smoked heals the smoker with its opium (vg13
    ///     bicaridine) and tannic acid (vg13 kelotane).
    /// </summary>
    [Test]
    public async Task AnAmbrosiaBluntHealsItsSmoker()
    {
        await AddAtmosphere();
        await SpawnTarget("VgProduceAmbrosiavulgaris");
        await InteractUsing("PaperRolling");
        await RunTicks(2);
        var blunt = FindBlunt();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        solutions.TryGetSolution(blunt, "smokable", out _, out var filling);
        Assert.That(filling!.GetTotalPrototypeQuantity("opium"), Is.GreaterThan(FixedPoint2.Zero), "the blunt holds opium");
        Assert.That(filling.GetTotalPrototypeQuantity("tannic_acid"), Is.GreaterThan(FixedPoint2.Zero), "and tannic acid");

        await Server.WaitPost(() =>
        {
            var proto = Server.ResolveDependency<IPrototypeManager>();
            var damageable = SEntMan.System<DamageableSystem>();
            damageable.TryChangeDamage(SPlayer, new DamageSpecifier(proto.Index<DamageTypePrototype>("Brute"), 30).WithVgZone("chest"), true);
            damageable.TryChangeDamage(SPlayer, new DamageSpecifier(proto.Index<DamageTypePrototype>("Burn"), 30).WithVgZone("chest"), true);
            SEntMan.System<InventorySystem>().TryUnequip(SPlayer, "mask", force: true);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, blunt, "mask", force: true));
            SEntMan.System<SmokingSystem>().SetSmokableState(blunt, SmokableState.Lit);
        });
        var brute = Damage(SPlayer, "Brute");
        var burn = Damage(SPlayer, "Burn");
        Assert.That(brute, Is.GreaterThan(FixedPoint2.Zero));

        await RunSeconds(20f);
        Assert.That(SEntMan.Deleted(blunt), Is.False);
        Assert.That(Damage(SPlayer, "Brute"), Is.LessThan(brute), "the opium healed brute");
        Assert.That(Damage(SPlayer, "Burn"), Is.LessThan(burn), "the tannic acid healed burns");
    }
}
