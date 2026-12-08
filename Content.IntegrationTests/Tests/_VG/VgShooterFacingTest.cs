using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 ClickOn() faces the shooter to what they clicked (face_atom), and they stay turned. The server turns them;
///     the client doesn't predict facing, so it can't snap back when the server's state arrives.
/// </summary>
[TestFixture]
[TestOf(typeof(RotateToFaceSystem))]
public sealed class VgShooterFacingTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task ShootingFacesTheShot()
    {
        // Weightless, the recoil would push the shooter back a tile and turn them that way.
        await AddGravity();
        var gun = await PlaceInHands("VgGunGlock");
        await RunSeconds(2);

        var playerPos = Transform.GetMapCoordinates(SPlayer);
        var aim = new MapCoordinates(playerPos.Position + new System.Numerics.Vector2(3, 0), playerPos.MapId);
        var wanted = Angle.FromWorldVec(new System.Numerics.Vector2(1, 0)).GetDir();

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<RotateToFaceSystem>().TryFaceAngle(CPlayer, Angle.FromDegrees(90)), Is.False,
                "the client doesn't predict facing");
        });

        await Client.WaitPost(() =>
        {
            var cXform = CEntMan.System<SharedTransformSystem>();
            var coords = cXform.ToCoordinates(aim);
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new RequestShootEvent
            {
                Gun = gun,
                Coordinates = CEntMan.GetNetCoordinates(coords),
            });
        });
        await RunTicks(30);

        Assert.That(Transform.GetWorldRotation(SPlayer).GetDir(), Is.EqualTo(wanted), "the server turned the shooter");
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.System<SharedTransformSystem>().GetWorldRotation(CPlayer).GetDir(), Is.EqualTo(wanted), "and they stay turned on the client");
        });
    }
}
