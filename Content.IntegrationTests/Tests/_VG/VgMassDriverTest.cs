#nullable enable
using System.Numerics;
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Security;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 mass driver buttons (door_control.dm): a press opens the pod doors with its id_tag, two seconds later the
///     mass drivers throw what lies on them the way they face, 150 tiles, and five seconds after that the doors close.
/// </summary>
[TestFixture]
public sealed class VgMassDriverTest
{
    [Test]
    public async Task LaunchSequence()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();

        EntityUid button = default, driver = default, door = default, cargo = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 4; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            button = entMan.SpawnEntity("VgDriverButton", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            driver = entMan.SpawnEntity("VgMassDriver", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            // vg13 dir 4, east.
            entMan.System<SharedTransformSystem>().SetLocalRotation(driver, Angle.FromDegrees(90));
            door = entMan.SpawnEntity("BlastDoor", new EntityCoordinates(map.Grid, 2.5f, 0.5f));
            entMan.EnsureComponent<VgIdTagComponent>(door).IdTag = "chapelgun";
            cargo = entMan.SpawnEntity("Crowbar", new EntityCoordinates(map.Grid, 0.5f, 0.5f));

            var power = entMan.System<SharedPowerReceiverSystem>();
            power.SetNeedsPower(button, false);
            power.SetNeedsPower(driver, false);
            entMan.GetComponent<VgDriverButtonComponent>(button).IdTag = "chapelgun";
            entMan.GetComponent<VgMassDriverComponent>(driver).IdTag = "chapelgun";
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractHandEvent(cargo, button);
            entMan.EventBus.RaiseLocalEvent(button, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(entMan.GetComponent<VgDriverButtonComponent>(button).DriveAt, Is.Not.Null);
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<VgDriverButtonComponent>(button).CloseAt, Is.Not.Null);
            var x = entMan.System<SharedTransformSystem>().GetWorldPosition(cargo).X;
            Assert.That(x, Is.GreaterThan(1f), "thrown east");
            if (entMan.TryGetComponent<VgThrownComponent>(cargo, out var thrown))
                Assert.That(thrown.Range, Is.EqualTo(150));
        });

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            var b = entMan.GetComponent<VgDriverButtonComponent>(button);
            Assert.That(b.DriveAt, Is.Null);
            Assert.That(b.CloseAt, Is.Null);
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.Not.EqualTo(DoorState.Open));
        });

        await pair.CleanReturnAsync();
    }
}
