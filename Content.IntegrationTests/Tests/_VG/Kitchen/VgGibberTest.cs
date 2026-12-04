using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Kitchen;
using Content.Shared._VG.Kitchen;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Kitchen;

/// <summary>vg13 gibber.dm (VgGibberSystem).</summary>
public sealed class VgGibberTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    [Test]
    public async Task MonkeyBecomesMeat()
    {
        await SpawnTarget("VgGibber");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var uid = SEntMan.GetEntity(Target!.Value);
        var comp = SEntMan.GetComponent<VgGibberComponent>(uid);
        var sys = SEntMan.System<VgGibberSystem>();
        Assert.That(comp.Overlay, Is.EqualTo("grjam"));

        EntityUid monkey = default;
        await Server.WaitPost(() =>
        {
            monkey = SEntMan.SpawnEntity("MobMonkey", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(sys.Allowed(monkey));
            Assert.That(sys.Abiotic(monkey), Is.False);
            // The player is dressed, so they can't go in.
            Assert.That(sys.Abiotic(SPlayer));
            var container = SEntMan.System<SharedContainerSystem>().GetContainer(uid, comp.Container);
            SEntMan.System<SharedContainerSystem>().Insert(monkey, container);
            sys.StartGibbing((uid, comp), SPlayer);
        });

        Assert.That(comp.Operating);
        Assert.That(comp.Overlay, Is.EqualTo("gruse"));
        await RunTicks(Pair.SecondsToTicks(5));
        Assert.That(comp.Operating, Is.False);
        Assert.That(SEntMan.Deleted(monkey) || SEntMan.IsQueuedForDeletion(monkey));
        Assert.That(Count("VgFoodMeatAnimalMonkey"), Is.EqualTo(2));
        Assert.That(Count("VgGibs"), Is.EqualTo(2));
        Assert.That(comp.Overlay, Is.EqualTo("grjam"));
    }
}
