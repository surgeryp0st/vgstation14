using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Kitchen;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 kitchen.dm: loading a bite onto a fork or spoon, eating it and feeding it to someone.</summary>
public sealed class VgUtensilTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private SharedSolutionContainerSystem Solutions => SEntMan.System<SharedSolutionContainerSystem>();

    private float Volume(EntityUid uid, string solution)
    {
        Solutions.TryGetSolution(uid, solution, out _, out var soln);
        return soln?.Volume.Float() ?? 0;
    }

    private float Chemicals(EntityUid mob)
    {
        var bloodstream = SEntMan.GetComponent<BloodstreamComponent>(mob);
        return Volume(mob, bloodstream.BloodSolutionName);
    }

    [Test]
    public async Task ForkLoadsABiteThenIsEaten()
    {
        await SpawnTarget("VgFoodChickenDrumstick");
        var food = STarget!.Value;
        var before = Volume(food, "food");
        var fork = SEntMan.GetEntity(await PlaceInHands("VgFork"));
        var utensil = SEntMan.GetComponent<VgUtensilComponent>(fork);

        await Interact();
        Assert.That(utensil.Loaded, Is.Not.Null);
        Assert.That(Volume(food, "food"), Is.EqualTo(before - 1).Within(0.01f), "a bite (bitesize 1) comes off");
        Assert.That(Volume(fork, "utensil"), Is.EqualTo(1).Within(0.01f));

        // One forkful at a time.
        await Interact();
        Assert.That(Volume(food, "food"), Is.EqualTo(before - 1).Within(0.01f));

        var chems = Chemicals(SPlayer);
        await UseInHand();
        Assert.That(utensil.Loaded, Is.Null);
        Assert.That(Volume(fork, "utensil"), Is.Zero);
        Assert.That(Chemicals(SPlayer), Is.GreaterThan(chems));
    }

    [Test]
    public async Task ForkWontTakeSoup()
    {
        await SpawnTarget("VgFoodAvocadomilkshake");
        var fork = SEntMan.GetEntity(await PlaceInHands("VgFork"));
        await Interact();
        Assert.That(SEntMan.GetComponent<VgUtensilComponent>(fork).Loaded, Is.Null);

        await Server.WaitPost(() => SEntMan.DeleteEntity(fork));
        var spoon = SEntMan.GetEntity(await PlaceInHands("VgSpoon"));
        await Interact();
        var utensil = SEntMan.GetComponent<VgUtensilComponent>(spoon);
        Assert.That(utensil.Loaded, Is.Not.Null);
        Assert.That(utensil.Liquid);
    }

    [Test]
    public async Task FeedsSomeoneElse()
    {
        await SpawnTarget("VgFoodChickenDrumstick");
        var spork = SEntMan.GetEntity(await PlaceInHands("VgSpork"));
        await Interact();
        var utensil = SEntMan.GetComponent<VgUtensilComponent>(spork);
        Assert.That(utensil.Loaded, Is.Not.Null);
        Assert.That(utensil.Liquid, Is.False, "a spork takes a drumstick as a forkful");

        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        var chems = Chemicals(victim);
        await Interact(awaitDoAfters: true);
        Assert.That(utensil.Loaded, Is.Null);
        Assert.That(Chemicals(victim), Is.GreaterThan(chems));
    }

    [Test]
    public async Task CanOpenerPopsACan()
    {
        await SpawnTarget("DrinkColaCan");
        var can = STarget!.Value;
        var openable = SEntMan.System<Content.Shared.Nutrition.EntitySystems.OpenableSystem>();
        Assert.That(openable.IsClosed(can));
        await InteractUsing("VgCanOpener");
        Assert.That(openable.IsClosed(can), Is.False);
    }

    [Test]
    public async Task EmptyForkAtTheEyesStabs()
    {
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        await PlaceInHands("VgFork");
        await Server.WaitPost(() => SEntMan.System<Content.Shared._VG.Combat.VgCombatSystem>().SetZone(SPlayer, "eyes"));
        await RunTicks(5);
        await Interact();
        await RunTicks(5);

        var body = SEntMan.System<Content.Shared._VG.Body.SharedVgBodySystem>();
        Assert.That(body.TryGetOrgan(victim, "eyes", out var eyes));
        Assert.That(eyes!.Damage, Is.InRange(3f, 4f), "3-4 to the eyes");
        var damage = SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(victim);
        Assert.That(damage.Float(), Is.GreaterThanOrEqualTo(7f), "and 7 brute to the head");
    }

    [Test]
    public async Task GlassesStopIt()
    {
        await SpawnTarget("MobHuman");
        var victim = STarget!.Value;
        await Server.WaitPost(() =>
        {
            var glasses = SEntMan.SpawnEntity("ClothingEyesGlassesMeson", SEntMan.GetComponent<TransformComponent>(victim).Coordinates);
            SEntMan.System<Content.Shared.Inventory.InventorySystem>().TryEquip(victim, glasses, "eyes", force: true);
            SEntMan.System<Content.Shared._VG.Combat.VgCombatSystem>().SetZone(SPlayer, "eyes");
        });
        await PlaceInHands("VgFork");
        await RunTicks(5);
        await Interact();
        await RunTicks(5);
        var body = SEntMan.System<Content.Shared._VG.Body.SharedVgBodySystem>();
        Assert.That(body.TryGetOrgan(victim, "eyes", out var eyes));
        Assert.That(eyes!.Damage, Is.Zero);
    }
}

