#nullable enable
using Content.IntegrationTests.Tests.Interaction;

namespace Content.IntegrationTests.Tests.Construction.Interaction;

[Ignore("VG: SS14 construction graph for walls, girders, grilles and windows; vg13 steps are tested in Tests/_VG/Construction")] // VG
public sealed class WallConstruction : InteractionTest
{
    [Test]
    public async Task ConstructWall()
    {
        await StartConstruction(Wall);
        await InteractUsing(Steel, 2);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
        ClientAssertPrototype(Girder, Target);
        await InteractUsing(Steel, 2);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
        AssertPrototype(WallSolid);
    }

    [Test]
    public async Task DeconstructWall()
    {
        await StartDeconstruction(WallSolid);
        await InteractUsing(Weld);
        AssertPrototype(Girder);
        await Interact(Wrench, Screw);
        AssertDeleted();
        await AssertEntityLookup((Steel, 4));
    }
}
