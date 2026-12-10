// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._VG.Shuttles;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Shuttles;
using Content.Shared.CCVar;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's escape shuttle on Box: called, it docks into the station at vg13's dock (its tiles the station's, doors
///     open, its air kept), and leaving lifts off with whoever is aboard, doors bolted, to Central Command, where the
///     round ends.
/// </summary>
[TestFixture]
public sealed class VgEscapeShuttleTest : GameTest
{
    public override PoolSettings PoolSettings => new() { DummyTicker = true, Dirty = true };

    [Test]
    public async Task EscapeShuttleDocksIntoTheStationAndLeaves()
    {
        var pair = Pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<ServerGameTicker>();
        var escape = server.System<VgEscapeShuttleSystem>();
        var maps = server.System<SharedMapSystem>();

        server.CfgMan.SetCVar(CCVars.EmergencyShuttleEnabled, true);
        server.CfgMan.SetCVar(CCVars.SpaceWind, false); // nobody is blown about by the air the docking arms take
        server.CfgMan.SetCVar(CCVars.GameDummyTicker, false);
        var gameMap = server.CfgMan.GetCVar(CCVars.GameMap);
        server.CfgMan.SetCVar(CCVars.GameMap, "VgBox");

        await server.WaitPost(() => ticker.RestartRound());
        await pair.RunTicksSync(25);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        var station = entMan.AllComponentsList<StationEmergencyShuttleComponent>().Single().Uid;
        var shuttleData = entMan.GetComponent<StationEmergencyShuttleComponent>(station);
        var centcommMap = entMan.GetComponent<StationCentcommComponent>(station).MapEntity!.Value;
        var original = shuttleData.EmergencyShuttle!.Value;
        Assert.That(server.Transform(original).MapUid, Is.EqualTo(centcommMap), "waits at Central Command");
        Assert.That(escape.Dock(station), Is.Not.Null, "Box has vg13's escape dock");
        var shuttleSys = server.System<ShuttleSystem>();
        var evacSys = server.System<EmergencyShuttleSystem>();
        evacSys.TransitTime = shuttleSys.DefaultTravelTime;
        var dockTime = server.CfgMan.GetCVar(CCVars.EmergencyShuttleDockTime);
        server.CfgMan.SetCVar(CCVars.EmergencyShuttleDockTime, 20);

        // As in a round, the station's atmosphere has been through a few cycles before the shuttle comes (Box's first
        // takes some seconds; tiles docked before then would wait for it).
        var stationGrid = server.Transform(escape.Dock(station)!.Value).GridUid!.Value;
        for (var i = 0; i < 60 && entMan.GetComponent<Content.Shared.Atmos.Components.GridAtmosphereComponent>(stationGrid).UpdateCounter < 3; i++)
        {
            await pair.RunSeconds(1);
        }

        await pair.WaitCommand("callshuttle 0:02");
        await pair.RunSeconds(12);

        EntityUid grid = default, rider = default, podRider = default;
        Vector2i seat = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(escape.Docked(station), "docked into the station");
            Assert.That(entMan.Deleted(original), "its grid is the station's now");
            var tiles = escape.DockedTiles(station).ToList();
            Assert.That(tiles, Has.Count.EqualTo(221));
            grid = server.Transform(escape.Dock(station)!.Value).GridUid!.Value;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);

            var doors = 0;
            foreach (var tile in tiles)
            {
                foreach (var uid in maps.GetAnchoredEntities(grid, gridComp, tile))
                {
                    if (entMan.TryGetComponent<DoorComponent>(uid, out var door))
                    {
                        doors++;
                        Assert.That(door.State, Is.EqualTo(DoorState.Open).Or.EqualTo(DoorState.Opening), "vg13 opens the shuttle's doors at the station");
                    }
                }
            }
            Assert.That(doors, Is.GreaterThan(0));

            // Someone aboard, on a floor of the shuttle's with air.
            var atmos = entMan.System<AtmosphereSystem>();
            // Its air came with it and stays (vg13's diagonal walls are airtight); it shares some with the airless
            // tiles at the dock. The engines outside its hull are space, as in vg13.
            var pressures = tiles.Select(t => atmos.GetTileMixture(grid, null, t)?.Pressure).Where(p => p != null).ToList();
            Assert.That(pressures.Count(p => p > 80f), Is.GreaterThanOrEqualTo(140), "the docked shuttle kept its air");
            seat = tiles.First(t => !maps.GetAnchoredEntities(grid, gridComp, t).Any()
                && atmos.GetTileMixture(grid, null, t) is { } air && air.Pressure > 80f);
            rider = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(grid, gridComp, seat));

            // Someone in an escape pod, on a free floor of it.
            var computer = entMan.AllComponentsList<VgPodComputerComponent>().First().Uid;
            var areaMap = entMan.GetComponent<Content.Server._VG.Areas.VgAreaMapComponent>(grid);
            var podArea = entMan.System<Content.Server._VG.Areas.VgAreaSystem>().GetArea(computer)!;
            // vg13's pods are a door and two seats, one at the computer: the other seat.
            var computerTile = maps.TileIndicesFor(grid, gridComp, server.Transform(computer).Coordinates);
            var podSeat = entMan.System<Content.Server._VG.Areas.VgAreaSystem>().TilesOf(areaMap, a => a == podArea)
                .First(t => t != computerTile && maps.GetAnchoredEntities(grid, gridComp, t).Any(entMan.HasComponent<Content.Shared.Buckle.Components.StrapComponent>));
            podRider = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(grid, gridComp, podSeat));
            Assert.That(entMan.GetComponent<AppearanceComponent>(computer), Is.Not.Null);
        });

        await pair.RunSeconds(8);

        EntityUid shuttle = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(escape.Docked(station), Is.False, "left the station");
            shuttle = shuttleData.EmergencyShuttle!.Value;
            Assert.That(entMan.HasComponent<EmergencyShuttleComponent>(shuttle));
            Assert.That(entMan.HasComponent<VgEscapeShuttleComponent>(shuttle));
            Assert.That(server.Transform(rider).GridUid, Is.EqualTo(shuttle), "whoever was aboard went with it");
            var pods = entMan.AllComponentsList<VgEscapePodComponent>().Select(p => p.Uid).ToList();
            Assert.That(pods, Has.Count.EqualTo(4), "Box's four escape pods left with it");
            Assert.That(pods, Does.Contain(server.Transform(podRider).GridUid!.Value), "with whoever was in them");
            var tile = maps.GetTileRef(grid, entMan.GetComponent<MapGridComponent>(grid), seat).Tile;
            Assert.That(server.ResolveDependency<ITileDefinitionManager>()[tile.TypeId].ID, Is.EqualTo("VgSpace"), "space where it was");
        });

        await pair.RunSeconds(shuttleSys.DefaultTravelTime + 3);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.Transform(shuttle).MapUid, Is.EqualTo(centcommMap), "at Central Command");
            Assert.That(server.Transform(rider).GridUid, Is.EqualTo(shuttle));
            Assert.That(evacSys.IsTargetEscaping(rider), "escaped");
            Assert.That(server.Transform(podRider).MapUid, Is.EqualTo(centcommMap), "the pods came to Central Command too");
            Assert.That(evacSys.IsTargetEscaping(podRider), "escaped in a pod");
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });

        server.CfgMan.SetCVar(CCVars.EmergencyShuttleDockTime, dockTime);
        server.CfgMan.SetCVar(CCVars.EmergencyShuttleEnabled, false);
        server.CfgMan.SetCVar(CCVars.SpaceWind, true);
        server.CfgMan.SetCVar(CCVars.GameMap, gameMap);
    }
}
