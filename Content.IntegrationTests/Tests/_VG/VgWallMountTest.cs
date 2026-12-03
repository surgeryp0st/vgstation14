#nullable enable
using System.Numerics;
using Content.Shared._VG.WallMount;
using Content.Shared.Interaction;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 wall objects stand on the floor turf next to the wall and are drawn onto it; they're used from the turfs
///     around that floor turf (two tiles out from the wall), not from behind the wall. vg13 tables join their icons up.
/// </summary>
[TestFixture]
public sealed class VgWallMountTest
{
    [Test]
    public async Task UsedFromAroundItsFloorTurf()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();

        EntityUid apc = default;
        EntityUid user = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 5; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            // A wall along y = 2; the APC stands on the floor below it, drawn 24 pixels up onto the wall.
            for (var x = -3; x <= 3; x++)
                entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid, x + 0.5f, 2.5f));
            apc = entMan.SpawnEntity("VgAPC", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            entMan.EnsureComponent<VgPixelOffsetComponent>(apc).Pixels = new Vector2(0, 24);
            entMan.Dirty(apc, entMan.GetComponent<VgPixelOffsetComponent>(apc));
            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
        });

        await pair.RunTicksSync(5);

        async Task<bool> CanReach(float x, float y)
        {
            var reach = false;
            await server.WaitPost(() =>
            {
                entMan.System<SharedTransformSystem>().SetCoordinates(user, new EntityCoordinates(map.Grid, x, y));
                reach = interaction.InRangeUnobstructed(user, apc);
            });
            return reach;
        }

        Assert.That(await CanReach(0.5f, 1.5f), Is.True, "standing on its turf");
        Assert.That(await CanReach(0.5f, 0.5f), Is.True, "two tiles out from the wall");
        Assert.That(await CanReach(1.5f, 0.5f), Is.True, "diagonal to its turf");
        Assert.That(await CanReach(1.5f, 1.5f), Is.True, "beside it along the wall");
        Assert.That(await CanReach(0.5f, -0.5f), Is.False, "three tiles out");
        Assert.That(await CanReach(0.5f, 3.5f), Is.False, "behind the wall");

        // The client draws it shifted up onto the wall.
        await pair.RunTicksSync(5);
        await pair.Client.WaitAssertion(() =>
        {
            var cApc = pair.ToClientUid(apc);
            var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(cApc);
            Assert.That(sprite.Offset.Y, Is.EqualTo(24f / 32f).Within(0.001f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TablesJoinUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        var tables = new EntityUid[4];
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -2; x <= 4; x++)
            for (var y = -2; y <= 3; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            // A row of three, and one on its own.
            for (var i = 0; i < 3; i++)
                tables[i] = entMan.SpawnEntity("VgTable", new EntityCoordinates(map.Grid, i + 0.5f, 0.5f));
            tables[3] = entMan.SpawnEntity("VgTableWood", new EntityCoordinates(map.Grid, 0.5f, 2.5f));
        });

        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            (string, Direction) Icon(EntityUid uid)
            {
                var sprite = pair.Client.EntMan.GetComponent<SpriteComponent>(pair.ToClientUid(uid));
                var layer = sprite[0];
                return (layer.RsiState.Name ?? "", sprite.DirectionOverride);
            }

            Assert.That(Icon(tables[0]), Is.EqualTo(("table_1tileendtable", Direction.East)));
            Assert.That(Icon(tables[1]), Is.EqualTo(("table_1tilethick", Direction.East)));
            Assert.That(Icon(tables[2]), Is.EqualTo(("table_1tileendtable", Direction.West)));
            Assert.That(Icon(tables[3]).Item1, Is.EqualTo("woodtable"));
        });

        await pair.CleanReturnAsync();
    }
}
