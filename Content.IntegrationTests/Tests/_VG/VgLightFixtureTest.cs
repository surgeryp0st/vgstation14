#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Lighting;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's light fixtures: the light comes out by hand, and the frame is wired and unwired.</summary>
public sealed class VgLightFixtureTest : InteractionTest
{
    [Test]
    public async Task HandTakesTheLightOut()
    {
        await SpawnTarget("VgLightFixture");
        var fixture = SEntMan.GetEntity(Target!.Value);
        var fixtures = SEntMan.System<SharedPoweredLightSystem>();
        Assert.That(fixtures.GetBulb(fixture), Is.Not.Null);

        // Unpowered, so not lit: it comes out at once.
        await Interact();
        Assert.That(fixtures.GetBulb(fixture), Is.Null);
        var held = HandSys.GetActiveItem((ToServer(Player), Hands));
        Assert.That(held, Is.Not.Null);
        Assert.That(SEntMan.HasComponent<VgLightItemComponent>(held!.Value));
    }

    [Test]
    public async Task FrameWiresIntoAFixtureAndBack()
    {
        await SpawnTarget("VgLightFrame");
        await InteractUsing(Cable);
        AssertPrototype("VgLightFixtureEmpty");
        await InteractUsing(Cut);
        AssertPrototype("VgLightFrame");
        await InteractUsing(Wrench);
        AssertDeleted();
    }

    [Test]
    public async Task FrameItemMountsOnAWall()
    {
        await SpawnTarget("WallSolid");
        var wall = SEntMan.GetEntity(Target!.Value);
        await PlaceInHands("VgLightFrameItem");
        await Interact();
        await RunTicks(5);
        var found = false;
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID != "VgLightFrame")
                    continue;
                found = true;
                // It hangs on the wall it was used on.
                var wallPos = SEntMan.GetComponent<TransformComponent>(wall).LocalPosition;
                var dir = (wallPos - xform.LocalPosition).GetDir();
                Assert.That(xform.LocalRotation.GetCardinalDir(), Is.EqualTo(dir));
            }
        });
        Assert.That(found, "no light fixture frame on the wall");
    }
}
