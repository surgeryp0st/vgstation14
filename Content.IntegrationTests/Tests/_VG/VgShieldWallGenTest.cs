#nullable enable
using System.Linq;
using Content.Server._VG.Machines;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 shield wall generators (shieldgen.dm): two charged, anchored, unlocked generators switched on put up a wall
///     on the tiles between them; switching one off takes it down. Locked controls refuse a hand.
/// </summary>
[TestFixture]
public sealed class VgShieldWallGenTest
{
    [Test]
    public async Task RaisesWallBetweenGenerators()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = entMan.System<SharedMapSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var sys = entMan.System<VgShieldWallGenSystem>();

        EntityUid a = default, b = default, user = default;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -1; x <= 6; x++)
            for (var y = -1; y <= 1; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            a = entMan.SpawnEntity("VgShieldWallGen", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            b = entMan.SpawnEntity("VgShieldWallGen", new EntityCoordinates(map.Grid, 4.5f, 0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            foreach (var gen in new[] { a, b })
            {
                xforms.AnchorEntity(gen);
                entMan.GetComponent<VgShieldWallGenComponent>(gen).StoredPower = 500f;
            }
        });
        // A machinery tick to see they're charged.
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var compA = entMan.GetComponent<VgShieldWallGenComponent>(a);
            Assert.That(compA.Powered, Is.True);
            // Locked: the hand does nothing.
            Assert.That(sys.TryToggle((a, compA), user), Is.False);
            foreach (var gen in new[] { a, b })
            {
                var comp = entMan.GetComponent<VgShieldWallGenComponent>(gen);
                comp.Locked = false;
                Assert.That(sys.TryToggle((gen, comp), user), Is.True);
                Assert.That(comp.Active, Is.True);
            }
        });

        await pair.RunSeconds(4.5f);

        int Walls() => entMan.EntityQuery<VgShieldWallComponent>().Count();
        await server.WaitAssertion(() =>
        {
            Assert.That(Walls(), Is.EqualTo(3), "a wall on each of the three tiles between them");
            // The walls stand between the generators.
            foreach (var wall in entMan.EntityQuery<VgShieldWallComponent>())
            {
                var pos = xforms.GetWorldPosition(wall.Owner);
                Assert.That(pos.X, Is.InRange(1f, 4.5f));
                Assert.That(pos.Y, Is.EqualTo(0.5f).Within(0.01f));
            }

            var compB = entMan.GetComponent<VgShieldWallGenComponent>(b);
            Assert.That(sys.TryToggle((b, compB), user), Is.True);
            Assert.That(compB.Active, Is.False);
        });

        await pair.RunSeconds(2.5f);
        await server.WaitAssertion(() => Assert.That(Walls(), Is.Zero));

        await pair.CleanReturnAsync();
    }
}
