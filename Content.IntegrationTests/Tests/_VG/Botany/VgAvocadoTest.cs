using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Botany.Produce;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Produce;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Nutrition;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 avocados (snacks/grown.dm): too tough to eat whole, halved and pitted with a blade.</summary>
public sealed class VgAvocadoTest : InteractionTest
{
    private EntityUid? Find(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>()
            .Where(m => m.EntityPrototype?.ID == id && !m.EntityDeleted)
            .Select(m => (EntityUid?) m.Owner)
            .FirstOrDefault();

    private bool Edible(EntityUid food)
    {
        var ev = new EdibleEvent(SPlayer);
        SEntMan.EventBus.RaiseLocalEvent(food, ref ev);
        return !ev.Cancelled;
    }

    private float Volume(EntityUid uid)
    {
        var sol = SEntMan.System<SharedSolutionContainerSystem>();
        return sol.TryGetSolution(uid, VgGrownSystem.Solution, out _, out var solution) ? solution.Volume.Float() : 0;
    }

    [Test]
    public async Task HalveThenPit()
    {
        await SpawnTarget("VgProduceAvocado");
        var avocado = STarget!.Value;
        float whole = 0;
        await Server.WaitPost(() =>
        {
            Assert.That(Edible(avocado), Is.False, "the skin is too tough");
            whole = Volume(avocado);
        });
        Assert.That(whole, Is.GreaterThan(0));

        await InteractUsing("KitchenKnife");
        AssertDeleted();
        var half = Find("VgProduceAvocadoCut");
        var pitted = Find("VgProduceAvocadoCutPitted");
        Assert.That(half, Is.Not.Null);
        Assert.That(pitted, Is.Not.Null);
        await Server.WaitPost(() =>
        {
            // Half the reagents each; the pit half can't be eaten or fed to the seed extractor.
            Assert.That(Volume(half!.Value), Is.EqualTo(whole / 2).Within(0.05f));
            Assert.That(Volume(pitted!.Value), Is.EqualTo(whole / 2).Within(0.05f));
            Assert.That(Edible(half.Value), Is.False);
            Assert.That(Edible(pitted.Value));
            Assert.That(SEntMan.HasComponent<VgGrownComponent>(half.Value), Is.False);
        });

        // The knife takes the pit out: an avocado seed of the line and another pitted half.
        var halfVolume = 0f;
        await Server.WaitPost(() => halfVolume = Volume(half!.Value));
        await Server.WaitPost(() => SEntMan.DeleteEntity(pitted!.Value));
        // (One of the halves went to the other hand: cut it there.)
        await Server.WaitPost(() =>
        {
            var knife = HandSys.GetActiveItem((ToServer(Player), Hands))!.Value;
            SEntMan.System<VgAvocadoCutSystem>().RemovePit((half!.Value, SEntMan.GetComponent<VgAvocadoComponent>(half.Value)), SPlayer, knife);
        });
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(half!.Value));
        var pit = Find("VgSeedsAvocadoseedWhole");
        Assert.That(pit, Is.Not.Null);
        var packet = SEntMan.GetComponent<VgSeedPacketComponent>(pit!.Value);
        Assert.That(packet.Seed?.Id, Is.EqualTo("VgSeedAvocado"));
        Assert.That(packet.State, Is.EqualTo("pit"));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(pit.Value).EntityName, Is.EqualTo("avocado seed"));
        var second = Find("VgProduceAvocadoCutPitted");
        Assert.That(second, Is.Not.Null);
        await Server.WaitPost(() => Assert.That(Volume(second!.Value), Is.EqualTo(halfVolume).Within(0.05f)));
    }
}
