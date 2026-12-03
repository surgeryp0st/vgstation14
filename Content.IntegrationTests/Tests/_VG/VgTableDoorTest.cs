#nullable enable
using Content.Shared._VG.Movement;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 table doors (table.dm): opened by walking into one, it shuts itself 2 s later; opened by a click, it stays
///     open. Shut, it's a table.
/// </summary>
[TestFixture]
public sealed class VgTableDoorTest
{
    [Test]
    public async Task ShutsAfterABump()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid bumped = default, clicked = default, user = default;
        await server.WaitPost(() =>
        {
            bumped = entMan.SpawnEntity("VgTableDoorWood", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            clicked = entMan.SpawnEntity("VgTableDoorReinforced", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var doors = entMan.System<SharedDoorSystem>();
            Assert.That(entMan.HasComponent<AccessReaderComponent>(bumped), Is.False);
            Assert.That(doors.TryOpen(bumped, user: user), Is.True);
            var ev = new VgDoorBumpOpenedEvent(user);
            entMan.EventBus.RaiseLocalEvent(bumped, ref ev);
            Assert.That(doors.TryOpen(clicked, user: user), Is.True);
        });

        await pair.RunSeconds(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(bumped).State, Is.EqualTo(DoorState.Open));
            Assert.That(entMan.GetComponent<DoorComponent>(clicked).State, Is.EqualTo(DoorState.Open));
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(bumped).State, Is.EqualTo(DoorState.Closed));
            Assert.That(entMan.GetComponent<DoorComponent>(clicked).State, Is.EqualTo(DoorState.Open));
        });

        await pair.CleanReturnAsync();
    }
}
