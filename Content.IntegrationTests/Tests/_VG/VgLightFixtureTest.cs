#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Lighting;
using Content.Shared._VG.Lighting;
using Content.Shared.Light.Components;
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

    [Test]
    public async Task FloorFrameInstallsAndWires()
    {
        await PlaceInHands("VgFloorLightFrameItem");
        await Interact(null, TargetCoords);
        await RunTicks(5);
        await AssertEntityLookup(("VgFloorLightFrame", 1));

        // One to a tile.
        await PlaceInHands("VgFloorLightFrameItem");
        await Interact(null, TargetCoords);
        await AssertEntityLookup(("VgFloorLightFrame", 1));
        Assert.That(HandSys.GetActiveItem((ToServer(Player), Hands)), Is.Not.Null);
    }

    [Test]
    public async Task FloorLightFrameWiresAndUnwires()
    {
        await SpawnTarget("VgFloorLightFrame");
        await InteractUsing(Cable);
        AssertPrototype("VgFloorLightEmpty");
        await InteractUsing(Cut);
        AssertPrototype("VgFloorLightFrame");
        await InteractUsing(Wrench);
        AssertDeleted();
    }

    [Test]
    public async Task SpotlightTakesALargeTube()
    {
        await SpawnTarget("VgSpotlight");
        var fixture = SEntMan.GetEntity(Target!.Value);
        var bulb = SEntMan.System<SharedPoweredLightSystem>().GetBulb(fixture);
        Assert.That(bulb, Is.Not.Null);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(bulb!.Value).EntityPrototype?.ID, Is.EqualTo("VgLightTubeLarge"));
        Assert.That(SEntMan.GetComponent<LightBulbComponent>(bulb.Value).Type, Is.EqualTo(LightBulbType.VgLargeTube));
    }

    [Test]
    public async Task WiredGlassMakesARgbLight()
    {
        await SpawnTarget("VgLightFixture");
        var fixture = SEntMan.GetEntity(Target!.Value);
        await InteractUsing("VgWiredGlass");
        Assert.That(SEntMan.GetComponent<VgLightFixtureComponent>(fixture).RgbUpgrade);
        await InteractUsing(Pry);
        Assert.That(SEntMan.GetComponent<VgLightFixtureComponent>(fixture).RgbUpgrade, Is.False);
        await AssertEntityLookup(("VgWiredGlass", 1));
        Assert.That(VgLightFixtureSystem.ParseColor("red"), Is.EqualTo(Color.FromHex("#FA8282")));
        Assert.That(VgLightFixtureSystem.ParseColor("00ff00"), Is.EqualTo(Color.FromHex("#00FF00")));
        Assert.That(VgLightFixtureSystem.ParseColor(""), Is.Null);
    }

    [Test]
    public async Task CableOnGlassMakesWiredGlass()
    {
        await SpawnTarget("SheetGlass1");
        await InteractUsing(Cable, 5);
        await AssertEntityLookup(("VgWiredGlass", 1));
        var held = HandSys.GetActiveItem((ToServer(Player), Hands));
        Assert.That(SEntMan.GetComponent<Content.Shared.Stacks.StackComponent>(held!.Value).Count, Is.EqualTo(3));
    }

    [Test]
    public async Task FlickerEnds()
    {
        await SpawnTarget("VgLightFixture");
        var fixture = SEntMan.GetEntity(Target!.Value);
        var sys = SEntMan.System<VgLightFixtureSystem>();
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>().SetNeedsPower(fixture, false));
        await RunTicks(30);
        var flickered = false;
        await Server.WaitPost(() => flickered = sys.Flicker(fixture, 2));
        Assert.That(flickered && sys.Flickering(fixture));
        await RunTicks(300);
        Assert.That(sys.Flickering(fixture), Is.False);
        Assert.That(SEntMan.GetComponent<PoweredLightComponent>(fixture).On);
    }
}
