using System.Linq;
using System.Collections.Generic;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Disease;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Nutrition;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 eating (snacks.dm attack(), consume(), after_consume()), drinking (imbibe()) and pills (try_feed()):
///     <see cref="VgEatingSystem"/> answers for vg mobs, SS14's stomachs for everything else.
/// </summary>
[TestFixture]
public sealed class VgEatingTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private float Volume(EntityUid food)
    {
        var edible = SEntMan.GetComponent<EdibleComponent>(food);
        return Solutions.TryGetSolution(food, edible.Solution, out _, out var solution) ? solution.Volume.Float() : 0;
    }

    /// <summary>A bread slice gets its nutriment from the loaf it's cut from; this one gets 10 units.</summary>
    private async Task<EntityUid> Slice()
    {
        var slice = SEntMan.GetEntity(await PlaceInHands("VgFoodBreadslice"));
        await Server.WaitPost(() => Fill(slice));
        return slice;
    }

    private void Fill(EntityUid slice)
    {
        var edible = SEntMan.GetComponent<EdibleComponent>(slice);
        Assert.That(Solutions.TryGetSolution(slice, edible.Solution, out var soln));
        Solutions.TryAddReagent(soln!.Value, "Nutriment", 10);
    }

    private float InBody(EntityUid mob, string reagent) => SEntMan.System<VgIngestionSystem>().ReagentAmount(mob, reagent);

    private async Task SetNutrition(EntityUid mob, float nutrition)
    {
        await Server.WaitPost(() => SEntMan.GetComponent<VgNutritionComponent>(mob).Nutrition = nutrition);
    }

    [Test]
    public async Task ABiteAClickWithNoDelay()
    {
        await AddAtmosphere();
        var slice = await Slice();
        var start = Volume(slice);
        var transfer = SEntMan.GetComponent<EdibleComponent>(slice).TransferAmount;
        var bite = transfer!.Value.Float();
        Assert.That(start, Is.GreaterThan(bite), "the slice takes more than one bite");

        await UseInHand();
        await RunTicks(5);
        Assert.That(Volume(slice), Is.EqualTo(start - bite).Within(0.01), "one bite, at once");
        Assert.That(InBody(SPlayer, "Nutriment"), Is.GreaterThan(0), "the bread went into the body");
        Assert.That(SEntMan.EntityQuery<Robust.Shared.Audio.Components.AudioComponent>().Select(x => x.FileName).Any(file => file.EndsWith("eatfood.ogg")),
            "a bite is heard: vg13's eatfood.ogg");

        // Nothing repeats on its own.
        await RunSeconds(3);
        Assert.That(Volume(slice), Is.EqualTo(start - bite).Within(0.01));
    }

    [Test]
    public async Task TheLastBiteLeavesTheTrashInHand()
    {
        await AddAtmosphere();
        var soup = SEntMan.GetEntity(await PlaceInHands("VgFoodBeetsoup"));
        // Hungry enough to finish it.
        await SetNutrition(SPlayer, 100);

        for (var i = 0; i < 60 && !SEntMan.Deleted(soup); i++)
        {
            await UseInHand();
            await RunTicks(3);
        }

        Assert.That(SEntMan.Deleted(soup), "the soup is eaten up");
        var held = SEntMan.System<SharedHandsSystem>().GetActiveItem(SPlayer);
        Assert.That(held, Is.Not.Null, "the bowl is left in hand");
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype!.ID, Is.EqualTo("VgTrashSnackBowl"));
    }

    [Test]
    public async Task TheOverfedCannotEat()
    {
        await AddAtmosphere();
        var slice = await Slice();
        var start = Volume(slice);
        await SetNutrition(SPlayer, 600);

        await UseInHand();
        await RunTicks(5);
        Assert.That(Volume(slice), Is.EqualTo(start), "fullness over 550 refuses");

        // vg13: the more you eat, the more you can eat.
        await Server.WaitPost(() => SEntMan.GetComponent<VgNutritionComponent>(SPlayer).OverEatDuration = 600);
        await UseInHand();
        await RunTicks(5);
        Assert.That(Volume(slice), Is.LessThan(start));
    }

    [Test]
    public async Task FeedingSomeoneTakesThreeSeconds()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var target = STarget!.Value;
        var slice = await Slice();
        var start = Volume(slice);

        await Interact(awaitDoAfters: false);
        await RunSeconds(1.5f);
        Assert.That(Volume(slice), Is.EqualTo(start), "do_mob() isn't over yet");

        await RunSeconds(2.5f);
        Assert.That(Volume(slice), Is.LessThan(start), "fed a bite");
        Assert.That(InBody(target, "Nutriment"), Is.GreaterThan(0));
        Assert.That(InBody(SPlayer, "Nutriment"), Is.Zero);
    }

    [Test]
    public async Task TheOverfedRefuseToBeFed()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var slice = await Slice();
        var start = Volume(slice);
        await SetNutrition(STarget!.Value, 600);

        await Interact(awaitDoAfters: false);
        await RunSeconds(4);
        Assert.That(Volume(slice), Is.EqualTo(start));
    }

    [Test]
    public async Task AMaskIsInTheWay()
    {
        await AddAtmosphere();
        var slice = await Slice();
        var start = Volume(slice);
        await Server.WaitPost(() =>
        {
            var mask = SEntMan.SpawnEntity("ClothingMaskGas", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, mask, "mask", force: true));
        });

        await UseInHand();
        await RunTicks(5);
        Assert.That(Volume(slice), Is.EqualTo(start));
    }

    [Test]
    public async Task AGulpOfADrink()
    {
        await AddAtmosphere();
        var glass = SEntMan.GetEntity(await PlaceInHands("DrinkGlass"));
        await Server.WaitPost(() =>
        {
            var edible = SEntMan.GetComponent<EdibleComponent>(glass);
            Assert.That(Solutions.TryGetSolution(glass, edible.Solution, out var soln));
            Solutions.TryAddReagent(soln!.Value, "Water", 30);
        });
        // Being full doesn't stop a drink.
        await SetNutrition(SPlayer, 600);

        await UseInHand();
        await RunTicks(5);
        Assert.That(Volume(glass), Is.EqualTo(25).Within(0.01), "vg13 amount_per_imbibe");
        Assert.That(SEntMan.Deleted(glass), Is.False);
    }

    [Test]
    public async Task BeingFedADrinkIsABiggerGulp()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var glass = SEntMan.GetEntity(await PlaceInHands("DrinkGlass"));
        await Server.WaitPost(() =>
        {
            var edible = SEntMan.GetComponent<EdibleComponent>(glass);
            Assert.That(Solutions.TryGetSolution(glass, edible.Solution, out var soln));
            Solutions.TryAddReagent(soln!.Value, "Water", 30);
        });

        await Interact(awaitDoAfters: false);
        await RunSeconds(4);
        Assert.That(Volume(glass), Is.EqualTo(24).Within(0.01), "vg13 gulp_size: a fifth of what's in it");
    }

    [Test]
    public async Task APillGoesDownWhole()
    {
        await AddAtmosphere();
        var pill = SEntMan.GetEntity(await PlaceInHands("PillPotassiumIodide"));
        await UseInHand();
        await RunTicks(5);
        Assert.That(SEntMan.Deleted(pill));
    }

    [Test]
    public async Task InfectedFoodInfects()
    {
        await AddAtmosphere();
        var slice = await Slice();
        var diseases = SEntMan.System<VgDiseaseSystem>();
        string key = default!;
        await Server.WaitPost(() =>
        {
            var virus = VgDisease.OfForm(VgPathogenForm.Virus);
            diseases.MakeRandom(virus, (100, 100), (100, 100), null, new Dictionary<VgEffectDanger, float> { [VgEffectDanger.Flavor] = 1 });
            foreach (var antigen in virus.Antigens)
                diseases.SetAntibody(SPlayer, antigen, 0);
            Assert.That(diseases.Contaminate(slice, virus, forced: true), "the slice carries it");
            key = virus.Key;
        });

        await UseInHand();
        await RunTicks(5);
        var carried = SEntMan.GetComponent<VgDiseaseCarrierComponent>(SPlayer).Diseases;
        Assert.That(carried.ContainsKey(key), "vg13: 100% from eating it");
    }

    [Test]
    public async Task OtherMobsStillEatTheSs14Way()
    {
        await AddAtmosphere();
        await SpawnTarget("MobMouse");
        var mouse = STarget!.Value;
        Assert.That(SEntMan.HasComponent<VgNutritionComponent>(mouse), Is.False);

        EntityUid slice = default;
        float start = 0;
        await Server.WaitPost(() =>
        {
            slice = SEntMan.SpawnEntity("VgFoodBreadslice", SEntMan.GetComponent<TransformComponent>(mouse).Coordinates);
            Fill(slice);
            start = Volume(slice);
            Assert.That(SEntMan.System<IngestionSystem>().TryIngest(mouse, slice), "SS14's stomachs take it");
        });

        await RunSeconds(3);
        // SS14 eating repeats by itself, so the slice may be gone already.
        Assert.That(SEntMan.Deleted(slice) || Volume(slice) < start, "the mouse ate");
    }
}
