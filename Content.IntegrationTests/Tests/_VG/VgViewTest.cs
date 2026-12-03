using Content.Client._VG.View;
using Content.Shared._VG.CCVar;
using Content.IntegrationTests.Tests.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     BYOND's view: from the player's tile, walls are seen and what's behind them isn't, nor anything past vg13's
///     7 tiles; popups and chat bubbles ask the same.
/// </summary>
[TestFixture]
[TestOf(typeof(VgViewSystem))]
public sealed class VgViewTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    protected override async Task TearDown()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(VgCCVars.ByondView, false));
        await base.TearDown();
    }

    [Test]
    public async Task WallsHideWhatsBehindThem()
    {
        // Off by default for now; on for this test.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(VgCCVars.ByondView, true));

        for (var x = -1; x <= 4; x++)
        {
            for (var y = -1; y <= 4; y++)
                await SetTile("Plating", FromServer(Position(SPlayer).Offset(new System.Numerics.Vector2(x, y))));
        }

        var wall = await Spawn("WallSolid", FromServer(Position(SPlayer).Offset(new System.Numerics.Vector2(2, 0))));
        var behind = await Spawn("Crowbar", FromServer(Position(SPlayer).Offset(new System.Numerics.Vector2(3, 0))));
        var open = await Spawn("Crowbar", FromServer(Position(SPlayer).Offset(new System.Numerics.Vector2(0, 3))));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
        {
            var view = CEntMan.System<VgViewSystem>();
            view.FrameUpdate(0);
            Assert.That(view.Active, "BYOND's view is on for the player");
            var origin = view.Origin;
            Assert.That(view.SeenTile(origin + new Vector2i(2, 0)), "the wall itself is seen");
            Assert.That(view.SeenTile(origin + new Vector2i(3, 0)), Is.False, "behind it is black");
            Assert.That(view.SeenTile(origin + new Vector2i(0, 3)), "open floor is seen");
            var player = CEntMan.System<SharedTransformSystem>().GetMapCoordinates(CPlayer);
            // The test grid may be rotated: 10 tiles is past 7.5 whichever way.
            Assert.That(view.Seen(player.Offset(new System.Numerics.Vector2(0, 10f))), Is.False, "past vg13's 7 tiles of the camera is black");
            Assert.That(view.Seen(ToClient(behind)), Is.False, "popups and bubbles behind the wall don't show");
            Assert.That(view.Seen(ToClient(open)));
            Assert.That(view.Seen(ToClient(wall)));
        });
    }
}
