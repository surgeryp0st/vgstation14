using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Farm;
using Content.Shared._VG.Farm;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 eggincubator.dm box_cloner and farm_animals.dm box.</summary>
public sealed class VgBoxClonerTest : InteractionTest
{
    private int Count(string proto) => SEntMan.EntityQuery<MetaDataComponent>()
        .Count(m => m.EntityPrototype?.ID == proto);

    [Test]
    public async Task BoxMeatClonesIntoABox()
    {
        await SpawnTarget("VgBoxCloner");
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);
        var cloner = STarget!.Value;
        var comp = SEntMan.GetComponent<VgEggIncubatorComponent>(cloner);
        comp.SpeedBonus = 60;

        // Eggs aren't what it takes.
        await InteractUsing("VgFoodEgg");
        Assert.That(SEntMan.System<Robust.Shared.Containers.SharedContainerSystem>()
            .GetContainer(cloner, comp.Container).ContainedEntities, Is.Empty);

        // Pork is box meat too.
        await InteractUsing("VgFoodMeatBoxPig");
        Assert.That(Count("VgMobBox"), Is.Zero);
        await RunTicks(Pair.SecondsToTicks(5));
        Assert.That(Count("VgMobBox"), Is.EqualTo(1));
        Assert.That(Count("VgFoodMeatBoxPig"), Is.Zero);
    }

    [Test]
    public async Task BoxFattensAndButchersBySize()
    {
        await SpawnTarget("VgMobBox");
        var box = STarget!.Value;
        var comp = SEntMan.GetComponent<VgBoxComponent>(box);
        Assert.That(comp.Size, Is.EqualTo(2));
        comp.Fat = 1000;
        await RunTicks(Pair.SecondsToTicks(3));
        Assert.That(comp.Size, Is.EqualTo(3), "a size every 200 fat");
    }
}
