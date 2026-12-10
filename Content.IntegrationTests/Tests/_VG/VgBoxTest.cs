#nullable enable
using System.Linq;
using System.Collections.Generic;
using Content.Server.Atmos.EntitySystems;
using Content.Server._VG.Atmos;
using Content.Server.GameTicking;
using Content.Server.Light.Components;
using Content.Server.Power.Components;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Security;
using Content.Shared.Conveyor;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Components;
using Content.Shared.DeviceLinking.Systems;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Power.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's Box, the port's main map: the station runs on the rigged debug generators without the engine.
/// </summary>
[TestFixture]
public sealed class VgBoxTest
{
    private static readonly ProtoId<SourcePortPrototype> RightPort = "Right";
    private static readonly ProtoId<SourcePortPrototype> MiddlePort = "Middle";

    [Test]
    public async Task BoxIsPowered()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);
        });

        // Power ramps up over a few seconds.
        await pair.RunTicksSync(30 * 10);

        await server.WaitAssertion(() =>
        {
            var lights = 0;
            var lit = 0;
            var query = entMan.EntityQueryEnumerator<PoweredLightComponent, ApcPowerReceiverComponent>();
            while (query.MoveNext(out _, out _, out var receiver))
            {
                lights++;
                if (receiver.Powered)
                    lit++;
            }

            TestContext.Out.WriteLine($"{lit} of {lights} lights powered");
            Assert.That(lights, Is.GreaterThan(100));
            Assert.That(lit, Is.GreaterThanOrEqualTo(lights * 0.8), $"only {lit} of {lights} lights are powered");

            // vg13's always-lit places: space (the map's own light is full white) and the holodeck, which the
            // grid's roof leaves open.
            var areas = entMan.System<Content.Server._VG.Areas.VgAreaSystem>();
            var roofs = entMan.System<Content.Shared.Light.EntitySystems.SharedRoofSystem>();
            var mapSys = entMan.System<SharedMapSystem>();
            var areaQuery = entMan.EntityQueryEnumerator<Content.Server._VG.Areas.VgAreaMapComponent, Robust.Shared.Map.Components.MapGridComponent>();
            EntityUid box;
            Content.Server._VG.Areas.VgAreaMapComponent areaMap;
            Robust.Shared.Map.Components.MapGridComponent boxGrid;
            do
            {
                Assert.That(areaQuery.MoveNext(out box, out areaMap!, out boxGrid!));
            } while (entMan.HasComponent<Content.Shared._VG.Cargo.VgSupplyShuttleComponent>(box)); // the supply shuttle has areas too
            Assert.That(entMan.HasComponent<ImplicitRoofComponent>(box), Is.False);
            var roof = entMan.GetComponent<RoofComponent>(box);
            var open = 0;
            foreach (var tile in mapSys.GetAllTiles(box, boxGrid))
            {
                var area = areas.GetArea((box, areaMap), tile.GridIndices);
                var holodeck = area != null && area.Path.StartsWith("/area/holodeck");
                if (holodeck)
                    open++;
                Assert.That(roofs.IsRooved((box, boxGrid, roof), tile.GridIndices), Is.EqualTo(!holodeck), $"{area?.Path} at {tile.GridIndices}");
            }
            Assert.That(open, Is.GreaterThan(20));
            var mapUid = entMan.GetComponent<TransformComponent>(box).MapUid!.Value;
            Assert.That(entMan.GetComponent<Robust.Shared.Map.Components.MapLightComponent>(mapUid).AmbientLightColor, Is.EqualTo(Color.White));

            // The converter's LV runs reach every anchored machine that takes power (bar Box's gas chambers across
            // space, and the shuttles that dock).
            var machines = 0;
            var wired = 0;
            var machineQuery = entMan.EntityQueryEnumerator<ApcPowerReceiverComponent, Content.Server.Power.Components.ExtensionCableReceiverComponent>();
            var unwired = new List<string>();
            while (machineQuery.MoveNext(out var machine, out var power, out var cable))
            {
                // Portable machines (space heaters, scrubbers) only plug in once anchored.
                if (!power.NeedsPower || !entMan.GetComponent<TransformComponent>(machine).Anchored)
                    continue;
                machines++;
                if (cable.Provider != null)
                    wired++;
                else
                    unwired.Add(entMan.GetComponent<MetaDataComponent>(machine).EntityPrototype?.ID ?? "?");
            }
            TestContext.Out.WriteLine($"{wired} of {machines} machines on LV cable; not: {string.Join(", ", unwired)}");
            Assert.That(machines - wired, Is.LessThanOrEqualTo(20), $"{machines - wired} of {machines} machines aren't on LV cable: {string.Join(", ", unwired)}");

            // vg13 conveyor switches are levers linked to the belts with their id_tag: every lever runs its belts.
            var links = entMan.System<DeviceLinkSystem>();
            var levers = 0;
            var leverQuery = entMan.EntityQueryEnumerator<TwoWayLeverComponent, DeviceLinkSourceComponent>();
            while (leverQuery.MoveNext(out var lever, out _, out var source))
            {
                levers++;
                Assert.That(source.LinkedPorts.Count, Is.GreaterThan(0), entMan.ToPrettyString(lever).ToString());
                links.InvokePort(lever, RightPort);
                foreach (var belt in source.LinkedPorts.Keys)
                    Assert.That(entMan.GetComponent<ConveyorComponent>(belt).State, Is.Not.EqualTo(ConveyorState.Off));
                links.InvokePort(lever, MiddlePort);
            }
            Assert.That(levers, Is.EqualTo(7));

            // vg13 meters sit on pipes: nearly all find theirs and read a pressure (the dial's first state is meterX).
            var appearance = entMan.System<SharedAppearanceSystem>();
            var meters = 0;
            var reading = 0;
            var meterQuery = entMan.EntityQueryEnumerator<VgMeterComponent>();
            while (meterQuery.MoveNext(out var meter, out _))
            {
                meters++;
                if (appearance.TryGetData<string>(meter, VgMeterVisuals.State, out var state) && state != "meterX")
                    reading++;
            }
            TestContext.Out.WriteLine($"{reading} of {meters} meters on a pipe");
            Assert.That(meters, Is.GreaterThan(50));
            Assert.That(reading, Is.GreaterThanOrEqualTo(meters * 0.9));
            // One atmosphere is the dial's fourth notch.
            Assert.That(VgMeterSystem.DialState(101.325f), Is.EqualTo("meter1_4"));

            // vg13's station pets come out of their spawners.
            var pets = new Dictionary<string, int>();
            var metaQuery = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (metaQuery.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID is { } id && id.StartsWith("Mob"))
                    pets[id] = pets.GetValueOrDefault(id) + 1;
            }
            foreach (var pet in new[] { "MobCorgiIan", "MobCatRuntime", "MobMonkeyPunpun", "MobParrot" })
            {
                Assert.That(pets.GetValueOrDefault(pet), Is.EqualTo(1), pet);
            }
            Assert.That(pets.GetValueOrDefault("MobMonkey"), Is.EqualTo(11));

            // vg13's four brig cell timers each found their cell's door, locker and flasher.
            var timers = 0;
            var timerQuery = entMan.EntityQueryEnumerator<VgDoorTimerComponent>();
            while (timerQuery.MoveNext(out var timerUid, out var timer))
            {
                timers++;
                var name = entMan.ToPrettyString(timerUid).ToString();
                Assert.That(timer.Doors, Has.Count.EqualTo(1), name);
                Assert.That(timer.Lockers, Has.Count.EqualTo(1), name);
                Assert.That(timer.Flashers, Has.Count.EqualTo(1), name);
            }
            Assert.That(timers, Is.EqualTo(4));

            // vg13's seven tank storage units, three of them oxygen only.
            var dispensers = 0;
            var dispenserQuery = entMan.EntityQueryEnumerator<Content.Shared._VG.Atmos.VgTankDispenserComponent>();
            while (dispenserQuery.MoveNext(out _, out _))
            {
                dispensers++;
            }
            Assert.That(dispensers, Is.EqualTo(7));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13's airless turfs (the shuttles' engine bays, outside catwalks) start as vacuum, and the tiles under
    ///     objects that stand on space are space; the arrivals shuttle's cabin has air.
    /// </summary>
    [Test]
    public async Task AirlessTilesAreVacuum()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);
        });

        await pair.RunTicksSync(30 * 3);

        await server.WaitAssertion(() =>
        {
            // What vg13 stands on bare space (grilles, catwalks, pipes round the solars) is on the station's grid,
            // anchored, not floating on the map.
            var floating = new List<string>();
            var grilles = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var count = 0;
            while (grilles.MoveNext(out var grille, out var meta, out var gx))
            {
                if (meta.EntityPrototype?.ID != "VgGrille")
                    continue;
                count++;
                if (gx.GridUid == null || !gx.Anchored)
                    floating.Add(entMan.ToPrettyString(grille));
            }
            Assert.That(count, Is.GreaterThan(100));
            Assert.That(floating, Is.Empty, "grilles off the grid");

            // vg13's maps are never turned (SS14 loads a map at a random angle), and the camera can't be.
            var grids = entMan.EntityQueryEnumerator<Content.Shared.Station.Components.StationMemberComponent, TransformComponent>();
            while (grids.MoveNext(out var grid, out _, out var gridXform))
            {
                Assert.That(entMan.System<SharedTransformSystem>().GetWorldRotation(gridXform).Theta, Is.EqualTo(0).Within(1e-6),
                    $"{entMan.ToPrettyString(grid)} is the right way up");
            }
            Assert.That(server.CfgMan.GetCVar(Content.Shared.CCVar.CCVars.CameraRotationLocked), "the camera can't be turned");
            var atmos = entMan.System<AtmosphereSystem>();
            var xforms = entMan.System<SharedTransformSystem>();

            float Moles(EntityUid uid)
            {
                var xform = entMan.GetComponent<TransformComponent>(uid);
                var tile = entMan.System<SharedMapSystem>().TileIndicesFor(xform.GridUid!.Value,
                    entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(xform.GridUid!.Value),
                    xform.Coordinates);
                return atmos.GetTileMixture(xform.GridUid, xform.MapUid, tile)?.TotalMoles ?? 0f;
            }

            var heaters = 0;
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            var cabin = new List<float>();
            while (query.MoveNext(out var uid, out var meta))
            {
                switch (meta.EntityPrototype?.ID)
                {
                    case "VgShuttleEngineHeater":
                        heaters++;
                        Assert.That(Moles(uid), Is.LessThan(1f), $"{entMan.ToPrettyString(uid)} has air");
                        break;
                    case "SpawnPointLatejoin":
                        cabin.Add(Moles(uid));
                        break;
                }
            }

            Assert.That(heaters, Is.GreaterThan(0));
            Assert.That(cabin, Is.Not.Empty);
            Assert.That(cabin, Has.All.GreaterThan(50f), "the arrivals shuttle's cabin has air");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     Box is its whole z-level as one grid, space included (dmm2map --zlevel): SS14's emergency shuttle still finds
    ///     its dock there.
    /// </summary>
    [Test]
    public async Task EmergencyShuttleDocksOnTheZLevel()
    {
        EntityUid shuttleUid = default, rider = default;
        System.Numerics.Vector2 docked = default;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var station = entMan.EntityQuery<Content.Shared._VG.Movement.VgZLevelComponent>().Select(c => c.Owner).Single();
            entMan.System<SharedMapSystem>().CreateMap(out var mapId);
            var loader = entMan.System<Robust.Shared.EntitySerialization.Systems.MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(mapId, new Robust.Shared.Utility.ResPath("/Maps/Shuttles/emergency.yml"), out var shuttle));
            var config = entMan.System<Content.Server.Shuttles.Systems.DockingSystem>().GetDockingConfig(shuttle!.Value.Owner, station, "DockEmergency");
            Assert.That(config, Is.Not.Null, "a docking spot at Box's evac dock");

            Assert.That(entMan.System<Content.Server.Shuttles.Systems.ShuttleSystem>().TryFTLDock(shuttle.Value.Owner,
                entMan.GetComponent<Content.Shared.Shuttles.Components.ShuttleComponent>(shuttle.Value.Owner), station, "DockEmergency"));
            shuttleUid = shuttle.Value.Owner;
            var xforms = entMan.System<SharedTransformSystem>();
            docked = xforms.GetWorldPosition(shuttleUid);
            // Someone aboard, on a tile of the shuttle's.
            var tile = entMan.System<SharedMapSystem>().GetAllTiles(shuttleUid, entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(shuttleUid)).First();
            rider = entMan.SpawnEntity("MobHuman", new EntityCoordinates(shuttleUid,
                entMan.System<SharedMapSystem>().TileCenterToVector((shuttleUid, entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(shuttleUid)), tile.GridIndices)));
        });

        await pair.RunTicksSync(120);
        await server.WaitAssertion(() =>
        {
            var xforms = entMan.System<SharedTransformSystem>();
            Assert.That((xforms.GetWorldPosition(shuttleUid) - docked).Length(), Is.LessThan(0.01f), "the shuttle stays docked, not pushed off the station's space");
            Assert.That(entMan.GetComponent<TransformComponent>(rider).GridUid, Is.EqualTo(shuttleUid), "who's aboard stays on the shuttle");
        });

        await pair.CleanReturnAsync();
    }
}
