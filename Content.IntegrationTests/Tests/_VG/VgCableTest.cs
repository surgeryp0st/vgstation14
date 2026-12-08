#nullable enable
using System.Numerics;
using Content.Server._VG.Power;
using Content.Shared._VG.Power;
using Content.Shared.NodeContainer;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's power cable: joined by its ends (cable.dm get_connections) and laid from a coil (stacks/cable.dm).</summary>
[TestFixture]
public sealed class VgCableTest
{
    [Test]
    public async Task WiresJoinByTheirEnds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var coils = entMan.System<VgCableCoilSystem>();
        var grid = (map.Grid.Owner, map.Grid.Comp);

        EntityUid stubWest = default, through = default, crossing = default, stubEast = default;
        EntityUid onKnot = default, offKnot = default, apc = default;
        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x < 3; x++)
                mapSys.SetTile(grid, new Vector2i(x, 0), new Tile(plating));

            EntityUid Wire(int x, int d1, int d2)
            {
                var uid = entMan.SpawnEntity("VgCable", mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, 0)));
                coils.SetEnds((uid, entMan.GetComponent<VgCableComponent>(uid)), d1, d2);
                return uid;
            }

            // A stub going east, a wire running through the next turf with another crossing it, a stub coming back.
            stubWest = Wire(0, 0, 4);
            through = Wire(1, 4, 8);
            crossing = Wire(1, 1, 2);
            stubEast = Wire(2, 0, 8);
            onKnot = entMan.SpawnEntity("DebugGenerator", mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));
            offKnot = entMan.SpawnEntity("DebugGenerator", mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(1, 0)));
            apc = entMan.SpawnEntity("VgAPC", mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(2, 0)));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            object? Group(EntityUid uid, string node) => entMan.GetComponent<NodeContainerComponent>(uid).Nodes[node].NodeGroup;

            var net = Group(stubWest, "power");
            Assert.That(net, Is.Not.Null);
            Assert.That(Group(through, "power"), Is.SameAs(net), "the wire an end points at");
            Assert.That(Group(stubEast, "power"), Is.SameAs(net), "through to the far stub");
            Assert.That(Group(crossing, "power"), Is.Not.SameAs(net), "a wire that only crosses is not joined");
            Assert.That(Group(onKnot, "output"), Is.SameAs(net), "a machine joins the knot on its turf");
            Assert.That(Group(offKnot, "output"), Is.Not.SameAs(net), "but not a wire passing under it");
            Assert.That(Group(apc, "input"), Is.SameAs(net), "the APC charges from the wire under it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoilLaysAndJoinsCable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var coils = entMan.System<VgCableCoilSystem>();
        var grid = (map.Grid.Owner, map.Grid.Comp);

        EntityUid user = default, coil = default;
        EntityUid? first = null, second = null, onFloor = null;
        var start = 0;
        await server.WaitPost(() =>
        {
            var tiles = server.ResolveDependency<ITileDefinitionManager>();
            mapSys.SetTile(grid, new Vector2i(0, 0), new Tile(tiles["Plating"].TileId));
            mapSys.SetTile(grid, new Vector2i(1, 0), new Tile(tiles["Plating"].TileId));
            mapSys.SetTile(grid, new Vector2i(0, 1), new Tile(tiles["FloorSteel"].TileId));

            var here = mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0));
            user = entMan.SpawnEntity("MobHuman", here);
            coil = entMan.SpawnEntity("CableApcStack", here);
            start = entMan.GetComponent<StackComponent>(coil).Count;
            var coilEnt = (coil, entMan.GetComponent<VgCableCoilComponent>(coil));

            // turf_place: on the next turf it runs from the knot towards the user (west).
            first = coils.Place(coilEnt, grid, new Vector2i(1, 0), user, null);
            // cable_join: it points at the user, so a stub on the user's turf meets it.
            if (first is { } cable)
                coils.Join(coilEnt, (cable, entMan.GetComponent<VgCableComponent>(cable)), user);
            // Not under a floor tile.
            onFloor = coils.Place(coilEnt, grid, new Vector2i(0, 1), user, null);
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(first, Is.Not.Null);
            Assert.That(onFloor, Is.Null, "no cable on an intact floor");
            var laid = entMan.GetComponent<VgCableComponent>(first!.Value);
            Assert.That((laid.D1, laid.D2), Is.EqualTo((0, 8)));

            foreach (var uid in mapSys.GetAnchoredEntities(grid.Owner, grid.Comp, new Vector2i(0, 0)))
            {
                if (entMan.HasComponent<VgCableComponent>(uid))
                    second = uid;
            }
            Assert.That(second, Is.Not.Null, "the stub on the user's turf");
            var stub = entMan.GetComponent<VgCableComponent>(second!.Value);
            Assert.That((stub.D1, stub.D2), Is.EqualTo((0, 4)));
            Assert.That(entMan.GetComponent<StackComponent>(coil).Count, Is.EqualTo(start - 2), "a piece each");

            var a = entMan.GetComponent<NodeContainerComponent>(first.Value).Nodes["power"].NodeGroup;
            var b = entMan.GetComponent<NodeContainerComponent>(second.Value).Nodes["power"].NodeGroup;
            Assert.That(a, Is.Not.Null);
            Assert.That(b, Is.SameAs(a), "the two pieces are one network");
        });

        await pair.CleanReturnAsync();
    }
}
