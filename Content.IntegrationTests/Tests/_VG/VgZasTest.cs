#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 ZAS: rooms are zones with one mixture, doors keep zones apart but let air through when open, breaches
///     drain a room gradually, and a docked grid's zone shares air with the station's through open doors.
/// </summary>
[TestFixture]
public sealed class VgZasTest
{
    /// <summary>
    ///     Two sealed rooms of plating side by side, x 0..6 and 8..14 (y 0..6), with an airlock at (7, 3) between
    ///     them, both full of air. Space lies past the walls.
    /// </summary>
    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, EntityUid Grid, EntityUid Door)> Rooms()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        EntityUid door = default;
        await server.WaitPost(() =>
        {
            var mapSys = server.System<SharedMapSystem>();
            for (var x = -1; x <= 15; x++)
            for (var y = -1; y <= 7; y++)
            {
                mapSys.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), plating);
                var wall = x is -1 or 15 || y is -1 or 7 || x == 7 && y != 3;
                if (wall)
                    server.EntMan.SpawnEntity("WallReinforced", new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            }

            door = server.EntMan.SpawnEntity("Airlock", new EntityCoordinates(grid, 7.5f, 3.5f));
        });
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            var atmos = server.System<AtmosphereSystem>();
            for (var x = 0; x <= 14; x++)
            for (var y = 0; y <= 6; y++)
            {
                Fill(atmos.GetTileMixture(grid, null, new Vector2i(x, y), true));
            }
        });
        await server.WaitRunTicks(30);
        return (pair, grid, door);
    }

    private static void Fill(GasMixture? air)
    {
        if (air == null)
            return;
        air.Clear();
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        air.Temperature = Atmospherics.T20C;
    }

    private static (float Min, float Max) Pressures(AtmosphereSystem atmos, EntityUid grid, int fromX, int toX, int fromY = 0, int toY = 6)
    {
        var min = float.MaxValue;
        var max = 0f;
        for (var x = fromX; x <= toX; x++)
        for (var y = fromY; y <= toY; y++)
        {
            if (atmos.GetTileMixture(grid, null, new Vector2i(x, y)) is not { } air)
                continue;
            min = MathF.Min(min, air.Pressure);
            max = MathF.Max(max, air.Pressure);
        }

        return (min, max);
    }

    [Test]
    public async Task RoomsAreZonesThatShareTheirAir()
    {
        var (pair, grid, _) = await Rooms();
        var server = pair.Server;
        var atmos = server.System<AtmosphereSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(atmos.VgZasEnabled);
            var west = atmos.VgGetZone(grid, new Vector2i(0, 0));
            var east = atmos.VgGetZone(grid, new Vector2i(14, 6));
            Assert.That(west, Is.Not.Null);
            Assert.That(east, Is.Not.Null);
            Assert.That(atmos.VgGetZone(grid, new Vector2i(6, 6)), Is.SameAs(west), "one room is one zone");
            Assert.That(east, Is.Not.SameAs(west), "a door splits zones");
            Assert.That(atmos.VgGetZone(grid, new Vector2i(7, 3)), Is.Null, "a shut door's tile is in no zone");
            Assert.That(west!.Tiles, Has.Count.EqualTo(49));

            // A canister's worth of gas let out on one tile.
            atmos.GetTileMixture(grid, null, new Vector2i(1, 1))!.AdjustMoles(Gas.Nitrogen, 1000);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            var (min, max) = Pressures(atmos, grid, 0, 6);
            TestContext.Out.WriteLine($"west room {min:F1}-{max:F1} kPa");
            Assert.That(max - min, Is.LessThan(0.5f), "the gas is the whole room's at once");
            Assert.That(min, Is.GreaterThan(Atmospherics.OneAtmosphere + 15));
            var (eastMin, eastMax) = Pressures(atmos, grid, 8, 14);
            Assert.That(eastMax, Is.LessThan(Atmospherics.OneAtmosphere + 1), "none of it gets past the shut door");
            Assert.That(eastMin, Is.GreaterThan(Atmospherics.OneAtmosphere - 1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ABreachDrainsTheRoomGradually()
    {
        var (pair, grid, _) = await Rooms();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();

        // Knock out a wall of the west room: it opens onto space.
        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            foreach (var wall in mapSys.GetAnchoredEntities(grid, gridComp, new Vector2i(-1, 3)).ToList())
                entMan.DeleteEntity(wall);
        });

        var readings = new List<float>();
        for (var s = 0; s < 60; s += 2)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(2));
            await server.WaitAssertion(() =>
            {
                var (min, max) = Pressures(atmos, grid, 0, 6);
                readings.Add(max);
                TestContext.Out.WriteLine($"t={s + 2}s west room {min:F1}-{max:F1} kPa, east {Pressures(atmos, grid, 8, 14).Min:F1} kPa");
                Assert.That(max - min, Is.LessThan(0.5f), "the room drains as one");
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(readings[0], Is.GreaterThan(Atmospherics.OneAtmosphere * 0.6f), "it doesn't empty all at once");
            Assert.That(readings[2], Is.LessThan(readings[0]), "it keeps draining");
            Assert.That(readings[^1], Is.LessThan(5f), "until it is all but empty");
            Assert.That(Pressures(atmos, grid, 8, 14).Min, Is.GreaterThan(Atmospherics.OneAtmosphere - 1),
                "the room behind the shut door keeps its air");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnOpenDoorSharesAirWithoutMergingZones()
    {
        var (pair, grid, door) = await Rooms();
        var server = pair.Server;
        var atmos = server.System<AtmosphereSystem>();

        await server.WaitPost(() =>
        {
            for (var x = 8; x <= 14; x++)
            for (var y = 0; y <= 6; y++)
            {
                atmos.GetTileMixture(grid, null, new Vector2i(x, y), true)!.Clear();
            }
        });
        await server.WaitRunTicks(5);
        await server.WaitPost(() => server.System<SharedDoorSystem>().StartOpening(door));

        float first = 0;
        for (var s = 0; s < 40; s += 2)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(2));
            await server.WaitAssertion(() =>
            {
                var west = Pressures(atmos, grid, 0, 6).Min;
                var east = Pressures(atmos, grid, 8, 14).Max;
                TestContext.Out.WriteLine($"t={s + 2}s west {west:F1} kPa, east {east:F1} kPa");
                if (s == 2)
                    first = east;
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
            var west = Pressures(atmos, grid, 0, 6).Min;
            var east = Pressures(atmos, grid, 8, 14).Max;
            Assert.That(first, Is.LessThan(Atmospherics.OneAtmosphere * 0.45f), "air takes a while to cross");
            Assert.That(MathF.Abs(west - east), Is.LessThan(5f), "until both sides are alike");
            Assert.That(west + east, Is.InRange(Atmospherics.OneAtmosphere * 0.95f, Atmospherics.OneAtmosphere * 1.05f),
                "with none lost");
            Assert.That(atmos.VgGetZone(grid, new Vector2i(0, 0)), Is.Not.SameAs(atmos.VgGetZone(grid, new Vector2i(14, 6))),
                "zones don't merge across a door");
            Assert.That(atmos.VgGetZone(grid, new Vector2i(7, 3)), Is.Not.Null, "an open door's tile is in a zone");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A station room (x 0..3, airlock at x 4) and a shuttle grid placed so its airlock (its x 0) is the next tile
    ///     east, with its own room (its x 1..4) beyond: two grids that touch, as a docked supply shuttle does.
    /// </summary>
    [Test]
    public async Task DockedGridsShareAirThroughOpenDoors()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var station = map.Grid.Owner;
        var atmos = server.System<AtmosphereSystem>();
        var doors = server.System<SharedDoorSystem>();
        var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        EntityUid shuttle = default, stationDoor = default, shuttleDoor = default;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            for (var x = -1; x <= 4; x++)
            for (var y = -1; y <= 1; y++)
            {
                mapSys.SetTile(station, map.Grid.Comp, new Vector2i(x, y), plating);
                if (x == -1 || y != 0)
                    entMan.SpawnEntity("WallReinforced", new EntityCoordinates(station, x + 0.5f, y + 0.5f));
            }

            stationDoor = entMan.SpawnEntity("Airlock", new EntityCoordinates(station, 4.5f, 0.5f));

            var shuttleGrid = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            shuttle = shuttleGrid.Owner;
            entMan.System<SharedTransformSystem>().SetLocalPosition(shuttle, new Vector2(5, 0));
            for (var x = 0; x <= 5; x++)
            for (var y = -1; y <= 1; y++)
            {
                mapSys.SetTile(shuttle, shuttleGrid.Comp, new Vector2i(x, y), plating);
                if (x == 5 || y != 0)
                    entMan.SpawnEntity("WallReinforced", new EntityCoordinates(shuttle, x + 0.5f, y + 0.5f));
            }

            shuttleDoor = entMan.SpawnEntity("Airlock", new EntityCoordinates(shuttle, 0.5f, 0.5f));
            entMan.EnsureComponent<GridAtmosphereComponent>(shuttle);
            entMan.EnsureComponent<GasTileOverlayComponent>(shuttle);
            // Held in place, as a docked shuttle is, rather than pushed off by the station.
            entMan.System<SharedPhysicsSystem>().SetBodyType(shuttle, BodyType.Static);
        });
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 4; x++)
            {
                Fill(atmos.GetTileMixture(station, null, new Vector2i(x, 0), true));
                atmos.GetTileMixture(shuttle, null, new Vector2i(x, 0), true)?.Clear();
            }
        });
        await server.WaitRunTicks(30);

        // The station's airlock alone: the shuttle's shut door is a wall, not space.
        await server.WaitPost(() => doors.StartOpening(stationDoor));
        await server.WaitRunTicks(pair.SecondsToTicks(6));
        await server.WaitAssertion(() =>
        {
            var room = Pressures(atmos, station, 0, 3, 0, 0).Min;
            TestContext.Out.WriteLine($"station door open: station {room:F1} kPa");
            Assert.That(room, Is.GreaterThan(Atmospherics.OneAtmosphere - 1), "nothing vents into the docked shuttle's door");
        });

        await server.WaitPost(() => doors.StartOpening(shuttleDoor));
        for (var s = 0; s < 40; s += 4)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(4));
            await server.WaitAssertion(() =>
            {
                TestContext.Out.WriteLine($"t={s + 4}s station {Pressures(atmos, station, 0, 3, 0, 0).Min:F1} kPa, shuttle {Pressures(atmos, shuttle, 1, 4, 0, 0).Max:F1} kPa");
            });
        }

        await server.WaitAssertion(() =>
        {
            var room = Pressures(atmos, station, 0, 4, 0, 0).Min;
            var hold = Pressures(atmos, shuttle, 0, 4, 0, 0).Max;
            Assert.That(hold, Is.GreaterThan(Atmospherics.OneAtmosphere * 0.4f), "air crossed into the shuttle");
            Assert.That(MathF.Abs(room - hold), Is.LessThan(5f), "until both are alike");
            Assert.That(room + hold, Is.GreaterThan(Atmospherics.OneAtmosphere * 0.9f), "and none went to space");
        });

        // The shuttle leaves with both doors open: now the station's airlock opens onto space.
        await server.WaitPost(() => entMan.System<SharedTransformSystem>().SetLocalPosition(shuttle, new Vector2(50, 50)));
        await server.WaitRunTicks(pair.SecondsToTicks(30));
        await server.WaitAssertion(() =>
        {
            var room = Pressures(atmos, station, 0, 3, 0, 0).Max;
            TestContext.Out.WriteLine($"undocked: station {room:F1} kPa");
            Assert.That(room, Is.LessThan(10f), "the open airlock vents to space once the shuttle is gone");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     The playtest bug: the supply shuttle docked at Box and, with the station's airlock and the shuttle's door
    ///     open, both sides vented as if into space. They share their air instead.
    /// </summary>
    [Test]
    public async Task SupplyShuttleDocksAtBoxWithoutVenting()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<Content.Server.GameTicking.ServerGameTicker>();
            var opts = Robust.Shared.EntitySerialization.DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<Content.Shared.Maps.GameMapPrototype>("VgBox"), out _, opts);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(3));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await pair.RunTicksSync(pair.SecondsToTicks(4));
        TestContext.Out.WriteLine($"4 s of Box took {watch.ElapsedMilliseconds} ms");
        for (var w = 0; w < 3; w++)
        {
            watch.Restart();
            await pair.RunTicksSync(pair.SecondsToTicks(4));
            TestContext.Out.WriteLine($"then 4 s of Box took {watch.ElapsedMilliseconds} ms");
        }
        await server.WaitPost(() =>
        {
            var q = entMan.EntityQueryEnumerator<Content.Shared.Atmos.Components.GridAtmosphereComponent>();
            while (q.MoveNext(out var g, out var ga))
                TestContext.Out.WriteLine($"grid {entMan.ToPrettyString(g)}: {ga.Tiles.Count} atmos tiles");
            TestContext.Out.WriteLine($"managed memory {System.GC.GetTotalMemory(true) / 1048576} MB");
        });

        var supply = entMan.System<Content.Server._VG.Cargo.VgSupplySystem>();
        var atmos = entMan.System<AtmosphereSystem>();
        var doors = entMan.System<SharedDoorSystem>();
        var mapSys = entMan.System<SharedMapSystem>();
        var opened = new List<EntityUid>();
        var watched = new List<(EntityUid Grid, Vector2i Tile)>();

        await server.WaitPost(() =>
        {
            supply.EnsureShuttle();
            supply.Send();
            Assert.That(supply.AtStation);

            var dock = supply.Dock()!.Value;
            var port = supply.Contents(supply.Shuttle!.Value).First(u => entMan.HasComponent<Content.Shared._VG.Cargo.VgShuttlePortComponent>(u));
            foreach (var marker in new[] { dock, port })
            {
                var xform = entMan.GetComponent<TransformComponent>(marker);
                var grid = xform.GridUid!.Value;
                var gridComp = entMan.GetComponent<MapGridComponent>(grid);
                var tile = mapSys.TileIndicesFor(grid, gridComp, xform.Coordinates);
                watched.Add((grid, tile));
                foreach (var uid in mapSys.GetAnchoredEntities(grid, gridComp, tile))
                {
                    if (entMan.HasComponent<DoorComponent>(uid))
                        opened.Add(uid);
                }
            }
        });
        Assert.That(opened, Has.Count.GreaterThanOrEqualTo(2), "an airlock at the dock and the shuttle's door");

        await pair.RunTicksSync(pair.SecondsToTicks(3));
        await server.WaitPost(() =>
        {
            foreach (var door in opened)
                doors.StartOpening(door);
        });

        for (var s = 0; s < 12; s += 2)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(2));
            await server.WaitAssertion(() =>
            {
                var line = string.Join(", ", watched.Select(w => $"{atmos.GetTileMixture(w.Grid, null, w.Tile)?.Pressure:F1}"));
                TestContext.Out.WriteLine($"t={s + 2}s door tiles {line} kPa");
            });
        }

        await server.WaitAssertion(() =>
        {
            foreach (var door in opened)
                Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open), $"{entMan.ToPrettyString(door)}");
            var zones = watched.Select(w => atmos.VgGetZone(w.Grid, w.Tile)).ToList();
            Assert.That(zones, Has.None.Null, "both open doors' tiles are in zones");
            // Docked, the shuttle is part of the station's grid (vg13 moves its turfs): one grid, the doors open, one zone.
            Assert.That(watched.Select(w => w.Grid).Distinct().Count(), Is.EqualTo(1), "the shuttle merged into the station");
            var doorPressures = watched.Select(w => atmos.GetTileMixture(w.Grid, null, w.Tile)?.Pressure ?? 0).ToList();
            Assert.That(doorPressures.Max() - doorPressures.Min(), Is.LessThan(5f), "the shuttle's air and the station's are alike at the dock");
            Assert.That(zones.SelectMany(z => z!.Edges).Any(e => e.Kind == Content.Shared._VG.Atmos.VgZoneEdgeKind.Outside),
                Is.False, "neither opens onto space");
            foreach (var (grid, tile) in watched)
            {
                var pressure = atmos.GetTileMixture(grid, null, tile)?.Pressure ?? 0;
                Assert.That(pressure, Is.GreaterThan(80f), $"{entMan.ToPrettyString(grid)} {tile} kept its air");
            }

            // The shuttle came with its air (vg13 moves turfs with theirs; a new SS14 tile would be vacuum).
            var aboard = supply.DockedTiles.Select(t => atmos.GetTileMixture(supply.Shuttle!.Value, null, t)).Where(m => m != null).ToList();
            // Its inside, that is: the engines and bare corners outside the hull are space, as in vg13.
            Assert.That(aboard.Count(m => m!.Pressure > 80f), Is.GreaterThanOrEqualTo(40), "air all through the docked shuttle");
        });

        await pair.CleanReturnAsync();
    }
}
