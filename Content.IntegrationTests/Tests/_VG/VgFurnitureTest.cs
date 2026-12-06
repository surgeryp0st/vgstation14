#nullable enable
using Content.Shared.Buckle;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 furniture: catwalks join the catwalks beside them; a chair's buckle overlay (armrest, seatbelt) is drawn
///     over whoever is buckled in, only while they are.
/// </summary>
[TestFixture]
public sealed class VgFurnitureTest
{
    [Test]
    public async Task CatwalksJoinAndSeatbeltsShow()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();
        var buckle = entMan.System<SharedBuckleSystem>();

        EntityUid west = default, east = default, seat = default, mob = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -3; x <= 4; x++)
            for (var y = -3; y <= 3; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            EntityUid At(string proto, int x, int y) =>
                entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));

            west = At("VgCatwalk", 0, 0);
            east = At("VgCatwalk", 1, 0);
            seat = At("VgShuttleSeatRed", 3, 2);
            mob = At("MobHuman", 3, 2);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(10 / 30f));
        await server.WaitPost(() => Assert.That(buckle.TryBuckle(mob, null, seat, popup: false)));
        await pair.RunTicksSync(pair.SecondsToTicks(10 / 30f));

        bool Belted()
        {
            var cMob = pair.ToClientUid(mob);
            return pair.Client.EntMan.System<SpriteSystem>().LayerMapTryGet(cMob, "vgBuckleOverlay0", out _, false);
        }

        await pair.Client.WaitAssertion(() =>
        {
            string State(EntityUid uid) =>
                pair.Client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(uid))[0].RsiState.Name ?? "";

            Assert.That(State(west), Is.EqualTo("catwalk4"));
            Assert.That(State(east), Is.EqualTo("catwalk8"));
            Assert.That(Belted(), Is.True, "seatbelt over the buckled mob");
        });

        await server.WaitPost(() => Assert.That(buckle.TryUnbuckle(mob, null, popup: false)));
        await pair.RunTicksSync(pair.SecondsToTicks(10 / 30f));
        await pair.Client.WaitAssertion(() => Assert.That(Belted(), Is.False, "seatbelt gone when unbuckled"));

        await pair.CleanReturnAsync();
    }
}
