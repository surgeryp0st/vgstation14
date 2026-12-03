#nullable enable
using Content.Server._VG.Security;
using Content.Shared._VG.Security;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Lock;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 brig cell timer (brigdoors.dm): it finds its cell's door, locker and flasher by id_tag and opens the door;
///     starting it shuts the door and locks the locker, and when the time runs out they open again.
/// </summary>
[TestFixture]
public sealed class VgDoorTimerTest
{
    [Test]
    public async Task LocksTheCellUntilTimeRunsOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid timer = default, door = default, locker = default, flasher = default, lonely = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 8; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            var power = entMan.System<SharedPowerReceiverSystem>();
            door = entMan.SpawnEntity("VgWindoorSecure", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            entMan.AddComponent<VgIdTagComponent>(door).IdTag = "Cell 1";
            power.SetNeedsPower(door, false);
            locker = entMan.SpawnEntity("VgSecureClosetBrig", new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            entMan.AddComponent<VgIdTagComponent>(locker).IdTag = "Cell 1";
            flasher = entMan.SpawnEntity("VgFlasher", new EntityCoordinates(map.Grid, 6.5f, 0.5f));
            entMan.GetComponent<VgFlasherComponent>(flasher).IdTag = "Cell 1";

            timer = entMan.SpawnEntity("VgDoorTimer", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.GetComponent<VgDoorTimerComponent>(timer).IdTag = "Cell 1";
            power.SetNeedsPower(timer, false);
            lonely = entMan.SpawnEntity("VgDoorTimer", new EntityCoordinates(map.Grid, 8.5f, 0.5f));
            entMan.GetComponent<VgDoorTimerComponent>(lonely).IdTag = "Cell 9";
            power.SetNeedsPower(lonely, false);

            var system = entMan.System<VgDoorTimerSystem>();
            system.FindTargets((timer, entMan.GetComponent<VgDoorTimerComponent>(timer)));
            system.FindTargets((lonely, entMan.GetComponent<VgDoorTimerComponent>(lonely)));
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgDoorTimerComponent>(timer);
            Assert.That(comp.Doors, Is.EqualTo(new[] { door }));
            Assert.That(comp.Lockers, Is.EqualTo(new[] { locker }));
            Assert.That(comp.Flashers, Is.EqualTo(new[] { flasher }));
            Assert.That(comp.Broken, Is.False);
            Assert.That(entMan.GetComponent<VgDoorTimerComponent>(lonely).Broken, Is.True, "nothing tagged Cell 9");
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open), "cells start open");
            Assert.That(entMan.GetComponent<MetaDataComponent>(timer).EntityName, Is.EqualTo("Cell 1"));

            comp.TimeLeft = 3;
            comp.Timing = true;
            Assert.That(entMan.System<VgDoorTimerSystem>().TimerStart((timer, comp)), Is.True);
            Assert.That(entMan.GetComponent<LockComponent>(locker).Locked, Is.True);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<VgDoorTimerComponent>(timer).Timing, Is.True);
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgDoorTimerComponent>(timer);
            Assert.That(comp.Timing, Is.False);
            Assert.That(comp.TimeLeft, Is.Zero);
            Assert.That(entMan.GetComponent<LockComponent>(locker).Locked, Is.False);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open)));

        await pair.CleanReturnAsync();
    }
}
