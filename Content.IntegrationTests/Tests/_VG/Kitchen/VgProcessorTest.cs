using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 processor.dm (VgProcessorSystem).</summary>
public sealed class VgProcessorTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task ProcessesFoodAndTakesOutGlands()
    {
        await SpawnTarget("VgFoodProcessor");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgProcessorComponent>(uid);
        var sys = SEntMan.System<VgProcessorSystem>();

        EntityUid carp = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            Assert.That(sys.AddTo((uid, comp), SEntMan.SpawnEntity("VgProducePotato", coords), SPlayer));
            Assert.That(sys.AddTo((uid, comp), SEntMan.SpawnEntity("VgFoodMeatAnimalMonkey", coords), SPlayer));
            carp = SEntMan.SpawnEntity("VgFoodMeatCarpmeat", coords);
            Assert.That(sys.AddTo((uid, comp), carp, SPlayer));
            // Three is all it holds, and it won't take what it can't process.
            Assert.That(sys.AddTo((uid, comp), SEntMan.SpawnEntity("VgProduceCarrot", coords), SPlayer), Is.False);
            sys.TurnOn((uid, comp), SPlayer);
        });

        Assert.That(comp.Processing);
        await RunTicks(Pair.SecondsToTicks(13));
        Assert.That(comp.Processing, Is.False);
        Assert.That(SEntMan.System<SharedContainerSystem>().GetContainer(uid, comp.Container).ContainedEntities, Is.Empty);

        Assert.That(Count("VgFoodFriesProcessed"), Is.EqualTo(1));
        Assert.That(Count("VgFoodFaggotProcessed"), Is.EqualTo(1));
        Assert.That(Count("VgProducePotato"), Is.Zero);
        Assert.That(Count("VgFoodCarppoisongland"), Is.EqualTo(1));
        Assert.That(SEntMan.EntityExists(carp), "carp meat comes back out, without its gland");
        Assert.That(SEntMan.HasComponent<VgPoisonSacsComponent>(carp), Is.False);
        SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(carp, "food", out _, out var sol);
        Assert.That(sol!.GetTotalPrototypeQuantity("CarpoToxin").Float(), Is.Zero);
    }

    [Test]
    public async Task HoneycombBecomesWax()
    {
        await SpawnTarget("VgFoodProcessor");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgProcessorComponent>(uid);
        var sys = SEntMan.System<VgProcessorSystem>();
        await Server.WaitPost(() =>
        {
            Assert.That(sys.AddTo((uid, comp), SEntMan.SpawnEntity("VgFoodHoneycomb", SEntMan.GetCoordinates(TargetCoords)), SPlayer));
            sys.TurnOn((uid, comp), SPlayer);
        });
        await RunTicks(Pair.SecondsToTicks(13));

        Assert.That(Count("VgFoodHoneycomb"), Is.Zero);
        var wax = SEntMan.EntityQuery<Content.Shared.Stacks.StackComponent>()
            .Where(s => s.StackTypeId == "VgWax").Sum(s => s.Count);
        Assert.That(wax, Is.EqualTo(4));
    }
}
