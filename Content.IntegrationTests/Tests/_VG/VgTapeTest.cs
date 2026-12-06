#nullable enable
using System.Linq;
using Content.Shared._VG.Security;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 tape (policetape.dm): two uses of a roll lay a straight run between the ends; breaking one length takes
///     the whole run; tape over an airlock keeps it shut.
/// </summary>
[TestFixture]
public sealed class VgTapeTest
{
    [Test]
    public async Task LayBreakAndDoor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgTapeSystem>();
        var mapSys = entMan.System<SharedMapSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid user = default, roll = default, door = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x <= 6; x++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), plating);
            user = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            roll = entMan.SpawnEntity("VgTapeRollPolice", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            door = entMan.SpawnEntity("Airlock", new EntityCoordinates(map.Grid, 6.5f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgTapeRollComponent>(roll);
            Assert.That(sys.LayTape((roll, comp), user), Is.False);
            Assert.That(comp.Placing, Is.True);
            xforms.SetCoordinates(user, new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            Assert.That(sys.LayTape((roll, comp), user), Is.True);
            var tapes = Tapes(entMan);
            Assert.That(tapes, Has.Length.EqualTo(4));
            Assert.That(tapes.All(t => entMan.GetComponent<VgTapeComponent>(t).IconState == "police_h"), Is.True);

            // Breaking one (harm, no access) takes them all.
            entMan.System<Content.Shared._VG.Combat.VgCombatSystem>().SetIntent(user, Content.Shared._VG.Combat.VgIntent.Harm);
            Assert.That(sys.BreakTape((tapes[1], entMan.GetComponent<VgTapeComponent>(tapes[1])), user, null), Is.True);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(Tapes(entMan), Is.Empty);
            var tape = sys.PlaceDoorTape((roll, entMan.GetComponent<VgTapeRollComponent>(roll)), door);
            Assert.That(tape, Is.Not.Null);
            Assert.That(entMan.GetComponent<VgTapeComponent>(tape!.Value).IconState, Is.EqualTo("police_door"));
            Assert.That(entMan.HasComponent<VgTapedDoorComponent>(door), Is.True);
            Assert.That(entMan.System<SharedDoorSystem>().TryOpen(door), Is.False);
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid[] Tapes(IEntityManager entMan)
    {
        var list = new System.Collections.Generic.List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<VgTapeComponent>();
        while (query.MoveNext(out var uid, out _))
            list.Add(uid);
        return list.ToArray();
    }
}
