#nullable enable
using Content.Server._VG.Doors;
using Content.Shared._VG.Doors;
using Content.Shared._VG.Security;
using Content.Shared.Doors.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 access controllers (airlock_program.dm): cycling to one side closes and bolts the other door and opens and
///     bolts that one; an access button sends its command to its controller.
/// </summary>
[TestFixture]
public sealed class VgAccessControllerTest
{
    [Test]
    public async Task CyclesTheDoors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid exterior = default, interior = default, controller = default, button = default, user = default;
        await server.WaitPost(() =>
        {
            EntityUid Door(string tag, float x)
            {
                var door = entMan.SpawnEntity("VgAirlock", new EntityCoordinates(map.Grid, x, 0.5f));
                entMan.EnsureComponent<VgIdTagComponent>(door).IdTag = tag;
                return door;
            }
            exterior = Door("ext", 0.5f);
            interior = Door("int", 3.5f);
            controller = entMan.SpawnEntity("VgAccessController", new EntityCoordinates(map.Grid, 1.5f, 1.5f));
            var comp = entMan.GetComponent<VgAccessControllerComponent>(controller);
            comp.IdTag = "control";
            comp.ExteriorTag = "ext";
            comp.InteriorTag = "int";
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(controller, false);
            button = entMan.SpawnEntity("VgAccessButton", new EntityCoordinates(map.Grid, 0.5f, 1.5f));
            var buttonComp = entMan.GetComponent<VgAccessButtonComponent>(button);
            buttonComp.MasterTag = "control";
            buttonComp.Command = "cycle_exterior";
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
            entMan.System<VgAccessControllerSystem>().Command((controller, entMan.GetComponent<VgAccessControllerComponent>(controller)), "cycle_int_door"));
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(interior).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(exterior).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(interior).BoltsDown, Is.True);
            Assert.That(entMan.GetComponent<DoorBoltComponent>(exterior).BoltsDown, Is.True);
            entMan.System<VgAccessControllerSystem>().Press((button, entMan.GetComponent<VgAccessButtonComponent>(button)), user);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(exterior).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(interior).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorBoltComponent>(interior).BoltsDown, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
