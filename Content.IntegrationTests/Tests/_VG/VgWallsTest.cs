#nullable enable
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 walls draw walltype + junction (smoothwall.dm): the BYOND dirs (north 1, south 2, east 4, west 8) of the
///     neighbours they join. Plain and reinforced walls join each other; shuttle walls join doors and shuttle fittings.
/// </summary>
[TestFixture]
public sealed class VgWallsTest
{
    [Test]
    public async Task WallsJoinUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid middle = default, east = default, north = default, west = default, shuttle = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -3; x <= 8; x++)
            for (var y = -3; y <= 3; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            EntityUid At(string proto, int x, int y) =>
                entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));

            middle = At("VgWall", 0, 0);
            east = At("VgWall", 1, 0);
            north = At("VgWall", 0, 1);
            west = At("VgWallReinforced", -1, 0);

            shuttle = At("VgWallShuttle", 5, 0);
            At("VgShuttleDoor", 6, 0);
            At("VgShuttleEngineHeater", 5, 1);
            At("VgWall", 4, 0); // not a shuttle wall: doesn't join
        });

        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            string State(EntityUid uid) =>
                pair.Client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(uid))[0].RsiState.Name ?? "";

            Assert.That(State(middle), Is.EqualTo("metal13"), "north, east and west");
            Assert.That(State(east), Is.EqualTo("metal8"));
            Assert.That(State(north), Is.EqualTo("metal2"));
            Assert.That(State(west), Is.EqualTo("rwall4"), "reinforced joins plain");
            Assert.That(State(shuttle), Is.EqualTo("swall5"), "door to the east, engine to the north");
        });

        await pair.CleanReturnAsync();
    }
}
