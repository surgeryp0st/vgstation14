using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Smoking;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Smoking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Content.Shared.Storage;
using Content.Shared.Temperature;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Smoking;

/// <summary>vg13 lighters, matches and matchboxes (VgLighterSystem), and what lights a cigarette.</summary>
public sealed class VgLighterTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private async Task<EntityUid> Hold(string id)
    {
        var item = await SpawnEntity(id, SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() => Assert.That(HandSys.TryPickupAnyHand(SPlayer, item)));
        await RunTicks(1);
        return item;
    }

    private async Task UseHeld(EntityUid item)
    {
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(SPlayer, item));
        await RunTicks(1);
    }

    private async Task UseOn(EntityUid target)
    {
        await Server.WaitPost(() => SEntMan.System<SharedInteractionSystem>()
            .UserInteraction(SPlayer, SEntMan.GetComponent<TransformComponent>(target).Coordinates, target));
        await RunTicks(1);
    }

    private async Task RunSeconds(float seconds)
    {
        var timing = Server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        await RunTicks((int) MathF.Ceiling(seconds * timing.TickRate));
    }

    private bool IsHot(EntityUid uid)
    {
        var hot = new IsHotEvent();
        SEntMan.EventBus.RaiseLocalEvent(uid, hot);
        return hot.IsHot;
    }

    private string Name(EntityUid uid) => SEntMan.GetComponent<MetaDataComponent>(uid).EntityName;

    private SmokableState Smoke(EntityUid uid) => SEntMan.GetComponent<SmokableComponent>(uid).State;

    /// <summary>
    ///     vg13 /lighter/attack_self(): lights (sure to with 5 or fewer units used), costing a unit, and shuts off; a
    ///     lit one is hot and named "lit cheap lighter". Its colour is picked when it spawns.
    /// </summary>
    [Test]
    public async Task CheapLighterLightsAndShutsOff()
    {
        await AddAtmosphere();
        var lighter = await Hold("VgLighter");
        var comp = SEntMan.GetComponent<VgLighterComponent>(lighter);
        Assert.That(new[] { "g", "r", "y", "c" }, Does.Contain(comp.Variant));
        Assert.That(IsHot(lighter), Is.False);

        await UseHeld(lighter);
        Assert.That(comp.Lit);
        Assert.That(comp.Fuel, Is.EqualTo(19));
        Assert.That(IsHot(lighter));
        Assert.That(Name(lighter), Is.EqualTo("lit cheap lighter"));

        await RunSeconds(0.6f); // the use delay
        await UseHeld(lighter);
        Assert.That(comp.Lit, Is.False);
        Assert.That(Name(lighter), Is.EqualTo("cheap lighter"));
    }

    /// <summary>vg13: a lit lighter burns a unit of fuel every 10 s, and shuts off when it runs out.</summary>
    [Test]
    public async Task LighterRunsOutOfFuel()
    {
        await AddAtmosphere();
        var lighter = await Hold("VgZippo");
        var comp = SEntMan.GetComponent<VgLighterComponent>(lighter);
        await UseHeld(lighter);
        Assert.That(comp.Lit);
        Assert.That(comp.Fuel, Is.EqualTo(99));

        await Server.WaitPost(() => comp.Fuel = 1);
        await RunSeconds(12.5f);
        Assert.That(comp.Lit, Is.False, "it shut off with its last unit");
        Assert.That(comp.Fuel, Is.EqualTo(0));

        await RunSeconds(0.6f);
        await UseHeld(lighter);
        Assert.That(comp.Lit, Is.False, "no fuel, no flame");
    }

    /// <summary>vg13 requires_oxygen: in vacuum only the shoal lighter lights.</summary>
    [Test]
    public async Task OnlyTheShoalLighterLightsInVacuum()
    {
        var cheap = await Hold("VgLighter");
        await UseHeld(cheap);
        Assert.That(SEntMan.GetComponent<VgLighterComponent>(cheap).Lit, Is.False);

        await Server.WaitPost(() => SEntMan.DeleteEntity(cheap));
        var vox = await Hold("VgLighterVox");
        await UseHeld(vox);
        Assert.That(SEntMan.GetComponent<VgLighterComponent>(vox).Lit);
    }

    /// <summary>vg13 /lighter/afterattack(): an unlit lighter used on a fuel tank fills back up.</summary>
    [Test]
    public async Task FuelTankRefuelsALighter()
    {
        await AddAtmosphere();
        var lighter = await Hold("VgLighter");
        await Server.WaitPost(() => SEntMan.GetComponent<VgLighterComponent>(lighter).Fuel = 3);
        var tank = await SpawnEntity("WeldingFuelTankFull", SEntMan.GetCoordinates(TargetCoords));
        await UseOn(tank);
        Assert.That(SEntMan.GetComponent<VgLighterComponent>(lighter).Fuel, Is.EqualTo(20));
        Assert.That(SEntMan.Deleted(tank), Is.False);
    }

    /// <summary>vg13 /cigarette/attackby(): a lit lighter lights a cigarette; a wet one won't light.</summary>
    [Test]
    public async Task ALitLighterLightsACigaretteButNotAWetOne()
    {
        await AddAtmosphere();
        var zippo = await Hold("VgZippo");
        await UseHeld(zippo);

        var cig = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(TargetCoords));
        await UseOn(cig);
        Assert.That(Smoke(cig), Is.EqualTo(SmokableState.Lit));

        var wet = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(wet, "smokable", out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(1), out _);
        });
        await UseOn(wet);
        Assert.That(Smoke(wet), Is.EqualTo(SmokableState.Unlit), "it appears to be wet");
    }

    /// <summary>vg13 /lighter/attack(): aimed at the mouth, a lit lighter lights the cigarette in someone else's.</summary>
    [Test]
    public async Task LightingACigaretteInSomeoneElsesMouth()
    {
        await AddAtmosphere();
        var other = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        var cig = await SpawnEntity("Cigarette", SEntMan.GetCoordinates(TargetCoords));
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(other, cig, "mask", force: true));
            SEntMan.System<VgCombatSystem>().SetZone(SPlayer, "mouth");
        });
        var lighter = await Hold("VgLighter");
        await Server.WaitPost(() => SEntMan.System<VgLighterSystem>().SetLit((lighter, SEntMan.GetComponent<VgLighterComponent>(lighter)), true));

        await UseOn(other);
        Assert.That(Smoke(cig), Is.EqualTo(SmokableState.Lit));
    }

    /// <summary>
    ///     vg13 matchbox: 21 matches, drawn full; one struck on the box lights, burns its 10 ticks and is a burnt
    ///     match; the box looks less full.
    /// </summary>
    [Test]
    public async Task AMatchStruckOnItsBoxBurnsDown()
    {
        await AddAtmosphere();
        var box = await SpawnEntity("VgMatchbox", SEntMan.GetCoordinates(TargetCoords));
        var storage = SEntMan.GetComponent<StorageComponent>(box);
        Assert.That(storage.Container.ContainedEntities, Has.Count.EqualTo(21));
        var appearance = SEntMan.System<SharedAppearanceSystem>();
        Assert.That(appearance.TryGetData<VgMatchboxFill>(box, VgMatchboxVisuals.Fill, out var fill) && fill == VgMatchboxFill.Full);

        var match = storage.Container.ContainedEntities.First();
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedContainerSystem>().Remove(match, storage.Container);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, match));
        });
        Assert.That(appearance.TryGetData(box, VgMatchboxVisuals.Fill, out fill) && fill == VgMatchboxFill.AlmostFull);

        await UseOn(box);
        var comp = SEntMan.GetComponent<VgMatchComponent>(match);
        Assert.That(comp.State, Is.EqualTo(VgFlameState.Lit), "struck on the box");
        Assert.That(Name(match), Is.EqualTo("lit match"));
        Assert.That(IsHot(match));
        Assert.That(storage.Container.ContainedEntities, Has.Count.EqualTo(20), "and not put back in it");

        await RunSeconds(20.5f);
        Assert.That(comp.State, Is.EqualTo(VgFlameState.Burnt));
        Assert.That(Name(match), Is.EqualTo("burnt match"));
        Assert.That(IsHot(match), Is.False);
    }

    /// <summary>vg13: a match goes out at once with too little oxygen.</summary>
    [Test]
    public async Task AMatchGoesOutInVacuum()
    {
        var match = await Hold("VgMatch");
        await Server.WaitPost(() => SEntMan.System<VgLighterSystem>().LightMatch((match, SEntMan.GetComponent<VgMatchComponent>(match))));
        await RunSeconds(2.2f);
        Assert.That(SEntMan.GetComponent<VgMatchComponent>(match).State, Is.EqualTo(VgFlameState.Burnt));
    }

    /// <summary>vg13 /strike_anywhere/afterattack(): a strike-anywhere match lights against anything but a mob.</summary>
    [Test]
    public async Task StrikeAnywhereMatchesLightOnAnything()
    {
        await AddAtmosphere();
        var match = await Hold("VgMatchStrikeAnywhere");
        var table = await SpawnEntity("Table", SEntMan.GetCoordinates(TargetCoords));
        await UseOn(table);
        Assert.That(SEntMan.GetComponent<VgMatchComponent>(match).State, Is.EqualTo(VgFlameState.Lit));
    }

    /// <summary>vg13 /matchbox/handle_item_insertion(): something hot put in lights every match in it.</summary>
    [Test]
    public async Task ALitMatchPutInTheBoxLightsThemAll()
    {
        await AddAtmosphere();
        var box = await SpawnEntity("VgMatchbox", SEntMan.GetCoordinates(TargetCoords));
        var match = await Hold("VgMatch");
        await Server.WaitPost(() =>
        {
            SEntMan.System<VgLighterSystem>().LightMatch((match, SEntMan.GetComponent<VgMatchComponent>(match)));
            var storage = SEntMan.GetComponent<StorageComponent>(box);
            SEntMan.System<SharedContainerSystem>().Remove(storage.Container.ContainedEntities.First(), storage.Container);
            Assert.That(SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>().Insert(box, match, out _, user: SPlayer, playSound: false));
        });
        var lit = SEntMan.GetComponent<StorageComponent>(box).Container.ContainedEntities
            .Count(m => SEntMan.GetComponent<VgMatchComponent>(m).State == VgFlameState.Lit);
        Assert.That(lit, Is.EqualTo(21));
    }
}
