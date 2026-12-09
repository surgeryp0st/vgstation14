#nullable enable
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server._VG.Areas;
using Content.Server._VG.Holomap;
using Content.Server._VG.PDA;
using Content.Server.GameTicking;
using Content.Shared._VG.Holomap;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.WallMount;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.EntitySerialization;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's areas on the converted Box, and the station holomap made from them.</summary>
[TestFixture]
public sealed class VgHolomapTest
{
    [Test]
    public async Task BoxAreasAndHolomap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitPost(() =>
        {
            var ticker = entMan.System<ServerGameTicker>();
            var opts = DeserializationOptions.Default with { InitializeMaps = true };
            ticker.LoadGameMap(server.ProtoMan.Index<GameMapPrototype>("VgBox"), out _, opts);

            // No waiting for the station's power.
            var query = entMan.EntityQueryEnumerator<VgStationMapComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(uid, false);
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var areas = entMan.System<VgAreaSystem>();
            var holomap = entMan.System<VgHolomapSystem>();
            var xformSys = entMan.System<SharedTransformSystem>();

            // A wall station map knows where it is.
            var maps = entMan.EntityQuery<VgStationMapComponent, TransformComponent>(true).Where(m => !m.Item1.Strategic).ToList();
            Assert.That(maps, Is.Not.Empty);
            var map = maps[0].Item1.Owner;
            var mapXform = maps[0].Item2;
            var grid = mapXform.GridUid!.Value;
            var area = areas.GetArea(map);
            Assert.That(area, Is.Not.Null);
            Assert.That(area!.Path, Does.StartWith("/area/"));
            Assert.That(area.Name, Is.Not.Empty.And.Not.Contain("improper"));
            TestContext.Out.WriteLine($"station map in {area.Name} ({area.Path})");

            // The first station map made the grid's picture and its small map.
            Assert.That(entMan.TryGetComponent<VgHolomapGridComponent>(grid, out var small));
            Assert.That(small!.Small, Has.Length.EqualTo(VgHolomap.SmallSize * VgHolomap.SmallSize * 4));
            Assert.That(small.Small.Count(b => b != 0), Is.GreaterThan(200));

            Assert.That(holomap.TryGetPicture(grid, out var palette, out var packed, out var markers));
            var pixels = new byte[VgHolomap.Size * VgHolomap.Size];
            var at = 0;
            for (var i = 0; i < packed.Length; i += 3)
            {
                var run = packed[i + 1] | packed[i + 2] << 8;
                for (var n = 0; n < run; n++)
                {
                    pixels[at++] = packed[i];
                }
            }
            Assert.That(at, Is.EqualTo(pixels.Length));
            Assert.That(pixels.Count(p => p != 0), Is.GreaterThan(10000), "the station is on the picture");
            Assert.That(palette.Length, Is.GreaterThan(6), "obstacles, paths and the departments' colours");
            Assert.That(markers.Select(m => m.State), Does.Contain("bar").And.Contain("eva").And.Not.Contain("bridge"));

            var mapTurf = areas.Turf(entMan.GetComponent<VgAreaMapComponent>(grid), entMan.System<SharedMapSystem>().LocalToTile(grid, entMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid), mapXform.Coordinates));
            TestContext.Out.WriteLine($"markers: {string.Join(" ", markers.Select(m => $"{m.State}@{m.X},{m.Y}"))}; station map at turf {mapTurf}");

            // For a look at it: VG_HOLOMAP_DUMP=<file.ppm>.
            if (Environment.GetEnvironmentVariable("VG_HOLOMAP_DUMP") is { Length: > 0 } dump)
            {
                using var file = File.Create(dump);
                var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{VgHolomap.Size} {VgHolomap.Size}\n255\n");
                file.Write(header);
                foreach (var p in pixels)
                {
                    var c = palette[p];
                    file.WriteByte((byte) (c.R * c.A * 255));
                    file.WriteByte((byte) (c.G * c.A * 255));
                    file.WriteByte((byte) (c.B * c.A * 255));
                }
            }

            // Used from its own tile, facing the wall it is on, it shows the map; one watcher at a time.
            var interact = entMan.System<SharedInteractionSystem>();
            var user = entMan.SpawnEntity("MobHuman", mapXform.Coordinates);
            var other = entMan.SpawnEntity("MobHuman", mapXform.Coordinates);
            var facing = entMan.GetComponent<VgPixelOffsetComponent>(map).Pixels.ToWorldAngle();
            xformSys.SetLocalRotation(user, facing);
            xformSys.SetLocalRotation(other, facing);

            interact.InteractHand(user, map);
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(user));
            interact.InteractHand(other, map);
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(other), Is.False, "someone else is watching");
            interact.InteractHand(user, map);
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(user), Is.False, "a second use closes it");

            interact.InteractHand(user, map);
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(user));
            entMan.DeleteEntity(other);
        });

        // Turning away takes it down.
        EntityUid watcher = default;
        await server.WaitPost(() =>
        {
            watcher = entMan.EntityQuery<VgHolomapWatcherComponent>().Single().Owner;
            var xform = entMan.GetComponent<TransformComponent>(watcher);
            entMan.System<SharedTransformSystem>().SetLocalRotation(watcher, xform.LocalRotation + Angle.FromDegrees(180));
        });
        await pair.RunTicksSync(5);

        EntityUid pda = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(watcher), Is.False);

            // The PDA's Station Holo-Map application: up on select, down on any other press.
            pda = entMan.SpawnEntity("PassengerPDA", entMan.GetComponent<TransformComponent>(watcher).Coordinates);
            var sys = entMan.System<VgPdaSystem>();
            var comp = entMan.GetComponent<VgPdaComponent>(pda);
            var id = entMan.GetComponent<Content.Shared.PDA.PdaComponent>(pda).ContainedId!.Value;
            entMan.System<Content.Shared.Access.Systems.SharedIdCardSystem>().TryChangeFullName(id, "Alice");
            sys.Install((pda, comp), VgPdaSystem.StationMap);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(watcher, pda));

            Press(entMan, pda, watcher, "app", ("id", VgPdaSystem.StationMap));
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(watcher));
            Assert.That(comp.CurrentApp, Is.Null, "the map application has no screen");
            Press(entMan, pda, watcher, "app", ("id", VgPdaSystem.Notekeeper));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(watcher), Is.False);

            // Dropped, it goes too.
            Press(entMan, pda, watcher, "app", ("id", VgPdaSystem.StationMap));
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(watcher));
            Assert.That(entMan.System<SharedHandsSystem>().TryDrop(watcher, pda));
        });
        await pair.RunTicksSync(5);

        // The bridge's strategic holomap: anyone next to it, as many at once; stepping away takes it down.
        EntityUid first = default, second = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(watcher), Is.False);

            var table = entMan.EntityQuery<VgStationMapComponent>(true).Single(m => m.Strategic).Owner;
            var at = entMan.GetComponent<TransformComponent>(table).Coordinates;
            first = entMan.SpawnEntity("MobHuman", at.Offset(new System.Numerics.Vector2(1, 0)));
            second = entMan.SpawnEntity("MobHuman", at.Offset(new System.Numerics.Vector2(0, 1)));
            var interact = entMan.System<SharedInteractionSystem>();
            interact.InteractHand(first, table);
            interact.InteractHand(second, table);
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(first));
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(second));
            entMan.System<SharedTransformSystem>().SetCoordinates(second, at.Offset(new System.Numerics.Vector2(0, 3)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(first), "still next to it");
            Assert.That(entMan.HasComponent<VgHolomapWatcherComponent>(second), Is.False, "walked away");
        });

        await pair.CleanReturnAsync();
    }

    private static void Press(IEntityManager entMan, EntityUid pda, EntityUid actor, string action, params (string, string)[] args)
    {
        var ev = new VgNanoActionEvent(actor, action, args.ToDictionary(a => a.Item1, a => a.Item2));
        entMan.EventBus.RaiseLocalEvent(pda, ref ev);
    }
}
