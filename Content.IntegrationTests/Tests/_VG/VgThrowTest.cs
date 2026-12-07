using System.Numerics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Status;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 throw_at(): throws go tile by tile, hit what's in the way, and land on a tile.
/// </summary>
[TestFixture]
[TestOf(typeof(VgTileMovementSystem))]
public sealed class VgThrowTest
{
    private static void Floor(IEntityManager entMan, Entity<MapGridComponent> grid, ITileDefinitionManager tiles, bool gravity = true)
    {
        var plating = new Tile(tiles["Plating"].TileId);
        var map = entMan.System<SharedMapSystem>();
        for (var x = 0; x < 16; x++)
        for (var y = 0; y < 8; y++)
        {
            map.SetTile(grid, grid.Comp, new Vector2i(x, y), plating);
        }

        var comp = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
        comp.Inherent = true;
        comp.Enabled = gravity;
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static Vector2 Pos(IEntityManager entMan, EntityUid uid) => entMan.GetComponent<TransformComponent>(uid).LocalPosition;

    [Test]
    public async Task ThrowsGoTileByTile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid thrower = default, landing = default, atWall = default, atMob = default, overLying = default, standing = default, lying = default;
        EntityUid slanted = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            entMan.SpawnEntity("WallSolid", At(map.Grid, 6, 3));
            standing = entMan.SpawnEntity("MobHuman", At(map.Grid, 5, 5));
            lying = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 7));
            entMan.System<VgStatusSystem>().Paralyse(lying, 100);

            var throwing = entMan.System<ThrowingSystem>();
            landing = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 1));
            atWall = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 3));
            atMob = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 5));
            overLying = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 7));

            // Four tiles east, onto open floor; at a wall three tiles off; at someone standing; past someone lying.
            // Turned in the hand before it's thrown: vg13 draws an item one way, and nothing spins in flight.
            entMan.System<SharedTransformSystem>().SetLocalRotation(landing, Angle.FromDegrees(70));
            Assert.That(throwing.TryThrow(landing, new Vector2(4.2f, 0.1f), user: thrower));
            // On a slant, past a wall corner: diagonal steps, round the corner.
            entMan.SpawnEntity("WallSolid", At(map.Grid, 10, 0));
            slanted = entMan.SpawnEntity("Crowbar", At(map.Grid, 9, 0));
            Assert.That(throwing.TryThrow(slanted, new Vector2(3, 3), user: thrower));
            Assert.That(throwing.TryThrow(atWall, new Vector2(8, 0), user: thrower));
            Assert.That(throwing.TryThrow(atMob, new Vector2(8, 0), user: thrower));
            Assert.That(throwing.TryThrow(overLying, new Vector2(6, 0), user: thrower));
        });

        // A second is plenty at 20 tiles a second.
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Pos(entMan, landing), Is.EqualTo(new Vector2(5.5f, 1.5f)), "lands on the clicked tile, at its centre");
                Assert.That(entMan.HasComponent<ThrownItemComponent>(landing), Is.False, "and the throw is over");
                Assert.That(entMan.GetComponent<TransformComponent>(landing).LocalRotation.Theta, Is.EqualTo(0).Within(0.001), "upright, not spun");
                Assert.That(entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(landing).AngularVelocity, Is.EqualTo(0f), "and not spinning");
                Assert.That(Pos(entMan, atWall), Is.EqualTo(new Vector2(5.5f, 3.5f)), "stops in front of the wall");
                Assert.That(Pos(entMan, atMob), Is.EqualTo(new Vector2(4.5f, 5.5f)), "stops at the person standing in the way");
                Assert.That(Pos(entMan, overLying), Is.EqualTo(new Vector2(7.5f, 7.5f)), "flies over someone lying down");
                Assert.That(Pos(entMan, slanted), Is.EqualTo(new Vector2(12.5f, 3.5f)), "a slanted throw lands where it was aimed, past the corner");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZeroGravityThrowsFlyOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs, gravity: false);
            entMan.SpawnEntity("WallSolid", At(map.Grid, 12, 2));
            item = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 2));
            // Aimed two tiles off: with no gravity it carries on to the wall.
            Assert.That(entMan.System<ThrowingSystem>().TryThrow(item, new Vector2(2, 0)));
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, item), Is.EqualTo(new Vector2(11.5f, 2.5f)), "flew on until the wall");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConveyorsStepItems()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var belt = entMan.SpawnEntity("ConveyorBelt", At(map.Grid, 4, 4));
            var conveyor = entMan.GetComponent<Content.Shared.Conveyor.ConveyorComponent>(belt);
            conveyor.State = Content.Shared.Conveyor.ConveyorState.Forward;
            conveyor.Powered = true;
            item = entMan.SpawnEntity("Crowbar", At(map.Grid, 4, 4));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            var moved = Pos(entMan, item) - new Vector2(4.5f, 4.5f);
            Assert.That(moved.Length(), Is.EqualTo(1f).Within(0.01f), "a whole tile off the one-tile belt");
        });

        await pair.CleanReturnAsync();
    }
}
