#nullable enable
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Movement.Components;
using Content.Shared.Slippery;
using Content.Shared.Stunnable;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Movement;

public sealed class SlippingTest : MovementTest
{
    public sealed partial class SlipTestSystem : TestListenerSystem<SlipEvent>;

    [Test]
    public async Task BananaSlipTest()
    {
        await SpawnTarget("TrashBananaPeel");

        // VG: vg13 slows down bare feet, so give the player shoes for a full speed baseline.
        await Server.WaitPost(() =>
        {
            var shoes = SEntMan.SpawnEntity("ClothingShoesColorBlack", SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.System<Content.Shared.Inventory.InventorySystem>().TryEquip(SPlayer, shoes, "shoes", silent: true, force: true);
            SEntMan.System<Content.Shared.Movement.Systems.MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(SPlayer);
        });
        await RunTicks(5);

        var modifier = Comp<MovementSpeedModifierComponent>(Player).SprintSpeedModifier;
        Assert.That(modifier, Is.EqualTo(1), "Player is not moving at full speed.");

        // Player is to the left of the banana peel.
        Assert.That(Delta(), Is.GreaterThan(0.5f));

        // VG: vg13's banana peel slips walkers too (Slip() with slip_on_walking), and vg13 tile movement steps on it
        // whatever the speed.
        await SetKey(EngineKeyFunctions.Walk, BoundKeyState.Down);
        await AssertFiresEvent<SlipEvent>(async () => await Move(DirectionFlag.East, 1f));

        // And the person that slipped was the player
        AssertEvent<SlipEvent>(predicate: @event => @event.Slipped == SPlayer);
        AssertComp<KnockedDownComponent>(true, Player);
    }
}

