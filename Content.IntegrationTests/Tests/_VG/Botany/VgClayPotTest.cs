using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 soil plots, plastic trays and clay pots (soil.dm, hydro_tools.dm, flora.dm).</summary>
public sealed class VgClayPotTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    private int StackCount(string id) =>
        SEntMan.EntityQuery<StackComponent>()
            .Where(s => SEntMan.GetComponent<MetaDataComponent>(s.Owner).EntityPrototype?.ID is { } p && p.StartsWith(id))
            .Sum(s => s.Count);

    private async Task Plant(string seed)
    {
        await Server.WaitPost(() =>
        {
            var tray = SEntMan.GetEntity(Target!.Value);
            var proto = ProtoMan.Index<VgSeedPrototype>(seed);
            SEntMan.System<VgHydroTraySystem>()
                .Plant((tray, SEntMan.GetComponent<VgHydroTrayComponent>(tray)), proto.Seed, proto.ID);
        });
    }

    [Test]
    public async Task EmptySoilShovelsAway()
    {
        await SpawnTarget("VgSoil");
        await InteractUsing("Shovel");
        AssertDeleted();
        Assert.That(StackCount("SpaceQuartz"), Is.EqualTo(2));
    }

    [Test]
    public async Task EmptyPlasticTrayWrenchesApart()
    {
        await SpawnTarget("VgHydroponicsTrayPlastic");
        await InteractUsing("Wrench");
        AssertDeleted();
        Assert.That(StackCount("SheetPlastic"), Is.EqualTo(3));
    }

    [Test]
    public async Task TransplantIntoClayPot()
    {
        await SpawnTarget("VgSoil");
        await Plant("VgSeedApple");
        await SpawnEntity("VgClayPot", SEntMan.GetCoordinates(PlayerCoords));

        // A shovel on a planted plot moves the plant into the pot next to you.
        await InteractUsing("Shovel");
        var tray = SEntMan.GetComponent<VgHydroTrayComponent>(SEntMan.GetEntity(Target!.Value));
        Assert.That(tray.Seed, Is.Null);
        Assert.That(Count("VgClayPot"), Is.EqualTo(0));

        var potted = SEntMan.EntityQuery<VgPottedPlantComponent>().Single();
        Assert.That(potted.PlantName, Is.EqualTo("apple tree"));
        Assert.That(potted.PlantState, Does.StartWith("stage-"));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(potted.Owner).EntityName, Is.EqualTo("potted apple tree"));

        // A shovel digs it out again, leaving the empty pot.
        Target = SEntMan.GetNetEntity(potted.Owner);
        await InteractUsing("Shovel");
        await RunTicks(5);
        Assert.That(Count("VgPottedPlantClaypot"), Is.EqualTo(0));
        Assert.That(Count("VgClayPot"), Is.EqualTo(1));
    }

    [Test]
    public async Task TransplantNeedsPot()
    {
        await SpawnTarget("VgSoil");
        await Plant("VgSeedApple");
        await InteractUsing("Shovel");
        Assert.That(SEntMan.GetComponent<VgHydroTrayComponent>(SEntMan.GetEntity(Target!.Value)).Seed, Is.Not.Null);
    }
}
