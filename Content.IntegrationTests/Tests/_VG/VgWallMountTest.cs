#nullable enable
using System.Collections.Generic;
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

    /// <summary>
    ///     Every interaction reaches as far as vg13's Adjacent(): the next turf, cardinal or diagonal; a diagonal is
    ///     cut off only when both corner turfs are blocked, and a border object (a directional window) blocks only
    ///     across its own edge. Tables don't block.
    /// </summary>
    [Test]
    public async Task ReachIsAdjacent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        var xformSys = entMan.System<SharedTransformSystem>();

        EntityUid user = default;
        EntityUid target = default;
        var spawned = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -3; x <= 4; x++)
            for (var y = -3; y <= 4; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            target = entMan.SpawnEntity("Crowbar", new EntityCoordinates(map.Grid, 1.5f, 1.5f));
        });

        async Task<bool> Reach(params (string Proto, float X, float Y, float Rot)[] obstacles)
        {
            var reach = false;
            await server.WaitPost(() =>
            {
                foreach (var e in spawned)
                    entMan.DeleteEntity(e);
                spawned.Clear();
                foreach (var (proto, x, y, rot) in obstacles)
                {
                    var e = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, x, y));
                    xformSys.SetLocalRotation(e, Angle.FromDegrees(rot));
                    spawned.Add(e);
                }
            });
            await pair.RunTicksSync(2);
            await server.WaitPost(() => reach = interaction.InRangeUnobstructed(user, target));
            return reach;
        }

        async Task Place(float x, float y)
        {
            await server.WaitPost(() =>
            {
                xformSys.SetCoordinates(target, new EntityCoordinates(map.Grid, x, y));
            });
        }

        // Diagonal.
        await Place(1.5f, 1.5f);
        Assert.That(await Reach(), Is.True, "open diagonal");
        Assert.That(await Reach(("WallSolid", 1.5f, 0.5f, 0)), Is.True, "diagonal past one wall");
        Assert.That(await Reach(("WallSolid", 1.5f, 0.5f, 0), ("WallSolid", 0.5f, 1.5f, 0)), Is.False,
            "diagonal between two walls");
        Assert.That(await Reach(("Table", 1.5f, 0.5f, 0), ("Table", 0.5f, 1.5f, 0)), Is.True,
            "tables don't block a diagonal");

        // Cardinal, past a directional window on the target's turf.
        await Place(0.5f, 1.5f);
        Assert.That(await Reach(("WindowDirectional", 0.5f, 1.5f, 0)), Is.False, "window on the near edge");
        Assert.That(await Reach(("WindowDirectional", 0.5f, 1.5f, 180)), Is.True, "window on the far edge");

        // Two tiles away is out of reach; something in your own hands is always in reach.
        await Place(0.5f, 2.5f);
        Assert.That(await Reach(), Is.False, "two tiles away");
        await server.WaitPost(() => entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>()
            .TryPickupAnyHand(user, target));
        Assert.That(await Reach(), Is.True, "held");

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
