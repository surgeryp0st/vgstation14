using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Atmos.EntitySystems;
using Content.Server._VG.Combat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Input;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle;
using Content.Shared.Cuffs;
using Content.Shared.DoAfter;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 resist(), from the Resist hotkey: grabs, chairs, fire and cuffs.</summary>
[TestFixture]
[TestOf(typeof(VgResistSystem))]
public sealed class VgResistTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [SetUp]
    public async Task SetUpResist()
    {
        await AddAtmosphere();
    }

    [Test]
    public async Task ResistingAPassiveGrabEndsIt()
    {
        await SpawnTarget("MobHuman");
        await Server.WaitPost(() => Assert.That(Server.System<VgGrabSystem>().TryGrab(STarget!.Value, SPlayer)));
        await RunTicks(5);
        Assert.That(SEntMan.HasComponent<VgGrabbedComponent>(SPlayer));

        await PressKey(VgKeyFunctions.VgResist);
        await RunTicks(5);
        Assert.That(SEntMan.HasComponent<VgGrabbedComponent>(SPlayer), Is.False, "out of the grab");
    }

    [Test]
    public async Task ResistingGetsOutOfAChair()
    {
        var chair = await Spawn("Chair", FromServer(Position(SPlayer)));
        await Server.WaitPost(() => Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(SPlayer, SPlayer, ToServer(chair))));
        await RunTicks(5);
        Assert.That(Server.System<SharedBuckleSystem>().IsBuckled(SPlayer));
        await RunSeconds(1); // SS14's buckle delay

        await PressKey(VgKeyFunctions.VgResist);
        await RunTicks(5);
        Assert.That(Server.System<SharedBuckleSystem>().IsBuckled(SPlayer), Is.False, "out of the chair");
    }

    [Test]
    public async Task StopDropAndRollPutsTheFireOut()
    {
        await Server.WaitPost(() =>
        {
            var flammable = SEntMan.GetComponent<FlammableComponent>(SPlayer);
            Server.System<FlammableSystem>().AdjustFireStacks(SPlayer, 1, flammable, ignite: true);
            Assert.That(flammable.OnFire);
        });
        await RunTicks(2);

        await PressKey(VgKeyFunctions.VgResist);
        await RunTicks(5);
        Assert.That(Server.System<StandingStateSystem>().IsDown(SPlayer), "dropped to the floor");

        // fire_stacks + 7 seconds of rolling.
        await RunSeconds(10);
        Assert.That(SEntMan.GetComponent<FlammableComponent>(SPlayer).OnFire, Is.False, "put out");
    }

    [Test]
    public async Task ResistingCuffsWorksThemOff()
    {
        var cuffs = await Spawn("Handcuffs", FromServer(Position(SPlayer)));
        await Server.WaitPost(() =>
            Assert.That(Server.System<SharedCuffableSystem>().TryAddNewCuffs(SPlayer, SPlayer, ToServer(cuffs))));
        await RunTicks(5);
        Assert.That(Server.System<SharedCuffableSystem>().IsCuffed(SPlayer));

        await PressKey(VgKeyFunctions.VgResist);
        await RunTicks(5);
        Assert.That(SEntMan.TryGetComponent<DoAfterComponent>(SPlayer, out var doAfters) && doAfters.DoAfters.Count > 0,
            "working the cuffs off");
    }
}
