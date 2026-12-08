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

    /// <summary>The cable takes its coil's colour, cut pieces keep it, every coil lays vg13 cable, a live cable shocks.</summary>
    [Test]
    public async Task ColoursCutsAndShocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var coils = entMan.System<VgCableCoilSystem>();
        var grid = (map.Grid.Owner, map.Grid.Comp);
        var yellow = Color.FromHex("#FFED00");

        EntityUid user = default, live = default;
        EntityUid? stub = null, fromHv = null;
        EntityUid piece = default, pieces = default, random = default;
        var deadShock = true;
        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x < 4; x++)
                mapSys.SetTile(grid, new Vector2i(x, 0), new Tile(plating));
            EntityCoordinates At(int x) => mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, 0));

            user = entMan.SpawnEntity("MobHuman", At(0));
            var coil = entMan.SpawnEntity("VgCableCoilYellow", At(0));
            stub = coils.Place((coil, entMan.GetComponent<VgCableCoilComponent>(coil)), grid, new Vector2i(1, 0), user, null);

            // SS14's high voltage coil lays vg13 cable as well.
            var hv = entMan.SpawnEntity("CableHVStack", At(0));
            fromHv = coils.Place((hv, entMan.GetComponent<VgCableCoilComponent>(hv)), grid, new Vector2i(0, 0), user, 1);

            random = entMan.SpawnEntity("VgCableCoilRandom", At(0));

            if (stub is { } laid)
            {
                var comp = entMan.GetComponent<VgCableComponent>(laid);
                Assert.That(comp.Color, Is.EqualTo(yellow), "the cable is its coil's colour");
                deadShock = coils.Shock(laid, user, 1f);
                piece = coils.SpawnCoil(At(1), 1, comp.Color);
                entMan.DeleteEntity(piece);

                // A stub is one length; a cable between two edges is two.
                coils.SetEnds((laid, comp), 4, 8);
                coils.Cut((laid, comp), user);
            }

            // A wire with a generator on its knot is live.
            live = entMan.SpawnEntity("VgCable", At(3));
            coils.SetEnds((live, entMan.GetComponent<VgCableComponent>(live)), 0, 8);
            entMan.SpawnEntity("DebugGenerator", At(3));
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(stub, Is.Not.Null);
            Assert.That(entMan.Deleted(stub!.Value), "cut");
            Assert.That(deadShock, Is.False, "a dead cable does not shock");
            Assert.That(fromHv, Is.Not.Null);
            Assert.That(entMan.HasComponent<VgCableComponent>(fromHv!.Value), "the high voltage coil lays vg13 cable");

            foreach (var uid in entMan.System<EntityLookupSystem>().GetEntitiesInRange<VgCableCoilComponent>(
                         mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(1, 0)), 0.4f))
            {
                pieces = uid.Owner;
                Assert.That(uid.Comp.Color, Is.EqualTo(yellow), "the pieces keep the cable's colour");
            }
            Assert.That(pieces.IsValid(), "cutting leaves the cable's lengths");
            Assert.That(entMan.GetComponent<StackComponent>(pieces).Count, Is.EqualTo(2));

            var picked = entMan.GetComponent<VgCableCoilComponent>(random);
            Assert.That(picked.RandomColors, Does.Contain(picked.Color), "a random coil picks one of its colours");

            Assert.That(coils.Shock(live, user, 1f), "a live cable shocks");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A knife cuts cable, wirecutters don't cut heavy cable and ordinary coil doesn't join it, the power monitor's
    ///     map has a vg13 cable's ends, and a reskinned backpack takes what vg13's backpack takes (the captain's gun).
    /// </summary>
    [Test]
    public async Task SharpItemsHeavyCableMonitorAndBags()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var coils = entMan.System<VgCableCoilSystem>();
        var interact = entMan.System<Content.Shared.Interaction.SharedInteractionSystem>();
        var hands = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
        var storage = entMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
        var grid = (map.Grid.Owner, map.Grid.Comp);

        EntityUid user = default, plain = default, heavy = default, heavyStub = default, console = default;
        var gunFits = false;
        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x < 4; x++)
                mapSys.SetTile(grid, new Vector2i(x, 0), new Tile(plating));
            EntityCoordinates At(int x) => mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(x, 0));

            user = entMan.SpawnEntity("MobHuman", At(0));
            EntityUid Wire(string proto, int x, int d1, int d2)
            {
                var uid = entMan.SpawnEntity(proto, At(x));
                coils.SetEnds((uid, entMan.GetComponent<VgCableComponent>(uid)), d1, d2);
                return uid;
            }
            plain = Wire("VgCable", 1, 0, 8);
            heavy = Wire("VgCableHeavy", 1, 1, 2);
            heavyStub = Wire("VgCableHeavy", 0, 0, 1);
            console = entMan.SpawnEntity("ComputerPowerMonitoring", At(3));

            void Use(string proto, EntityUid target)
            {
                var item = entMan.SpawnEntity(proto, At(0));
                Assert.That(hands.TryPickupAnyHand(user, item));
                interact.InteractUsing(user, item, target, entMan.GetComponent<TransformComponent>(target).Coordinates);
                entMan.DeleteEntity(item);
            }

            Use("KitchenKnife", plain);
            Use("Wirecutter", heavy);

            // Ordinary coil on a heavy stub: nothing laid, nothing used.
            var coil = entMan.SpawnEntity("CableApcStack", At(0));
            var before = entMan.GetComponent<StackComponent>(coil).Count;
            coils.Join((coil, entMan.GetComponent<VgCableCoilComponent>(coil)), (heavyStub, entMan.GetComponent<VgCableComponent>(heavyStub)), user);
            Assert.That(entMan.GetComponent<StackComponent>(coil).Count, Is.EqualTo(before), "ordinary coil does not join heavy cable");

            var bag = entMan.SpawnEntity("ClothingBackpackCaptain", At(0));
            var gun = entMan.SpawnEntity("VgGunLaserCaptain", At(0));
            gunFits = storage.CanInsert(bag, gun, out _);
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(plain), "a knife cuts a cable");
            Assert.That(entMan.Deleted(heavy), Is.False, "wirecutters do not cut heavy cable");
            Assert.That(gunFits, "the captain's gun goes in the captain's backpack");

            var chunks = entMan.GetComponent<Content.Shared.Power.PowerMonitoringCableNetworksComponent>(console).AllChunks;
            var chunk = chunks[SharedMapSystem.GetChunkIndices(new Vector2i(1, 0), Content.Shared.Power.SharedPowerMonitoringConsoleSystem.ChunkSize)];
            var ends = chunk.VgEnds[VgCableEnds.Index(SharedMapSystem.GetChunkRelative(new Vector2i(1, 0), Content.Shared.Power.SharedPowerMonitoringConsoleSystem.ChunkSize))];
            Assert.That(ends, Is.EqualTo(VgCableEnds.Bit(1) | VgCableEnds.Bit(2)), "the map has the ends of the cable left on the tile");
        });

        await pair.CleanReturnAsync();
    }
}
