#nullable enable
using System.Linq;
using System.Numerics;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Movement;
using Content.Shared.Doors.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 tile movement: a tile per step, vg13's delays, density, bumping and pulling.</summary>
[TestFixture]
public sealed class VgTileMovementTest
{
    /// <summary>
    ///     A floor from (0, 0) to (15, 15) with gravity.
    /// </summary>
    private static void Floor(IEntityManager entMan, Entity<MapGridComponent> grid, ITileDefinitionManager tiles)
    {
        var plating = new Tile(tiles["Plating"].TileId);
        var map = entMan.System<SharedMapSystem>();
        for (var x = 0; x < 16; x++)
        for (var y = 0; y < 16; y++)
        {
            map.SetTile(grid, grid.Comp, new Vector2i(x, y), plating);
        }

        var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static Vector2 Pos(IEntityManager entMan, EntityUid uid) => entMan.GetComponent<TransformComponent>(uid).LocalPosition;

    private static void Walk(IEntityManager entMan, EntityUid mob, Direction dir, bool enabled = true, bool running = true)
    {
        var mover = entMan.GetComponent<InputMoverComponent>(mob);
        if (!running)
            entMan.System<SharedMoverController>().SetSprinting((mob, mover), 0, walking: true);
        entMan.System<SharedMoverController>().SetVelocityDirection((mob, mover), dir, 0, enabled);
    }

    [Test]
    public async Task StepsATileAtATime()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid runner = default, walker = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            runner = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 0));
            walker = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 0));
            Assert.That(entMan.HasComponent<VgTileMoverComponent>(runner), "mobs move by tiles");
        });

        await server.WaitRunTicks(1);
        await server.WaitPost(() =>
        {
            Walk(entMan, runner, Direction.North);
            Walk(entMan, walker, Direction.North, running: false);
        });

        // The first step happens at once, a whole tile.
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, runner), Is.EqualTo(new Vector2(1.5f, 1.5f)), "a whole tile at once");
            var glide = entMan.GetComponent<VgGlideComponent>(runner);
            Assert.That(glide.Offset, Is.EqualTo(new Vector2(0, -1)), "drawn gliding from where it was");
        });

        await server.WaitRunTicks(29);
        await server.WaitAssertion(() =>
        {
            var run = Pos(entMan, runner);
            var walk = Pos(entMan, walker);
            Assert.Multiple(() =>
            {
                Assert.That(run.X, Is.EqualTo(1.5f), "straight");
                Assert.That(run.Y % 1, Is.EqualTo(0.5f).Within(0.0001f), "always on a tile's centre");
                Assert.That(walk.Y % 1, Is.EqualTo(0.5f).Within(0.0001f));
                Assert.That(run.Y, Is.GreaterThan(walk.Y + 2), "running is faster than walking");
                // vg13 humans run at most 7.6 tiles a second.
                Assert.That(run.Y - 0.5f, Is.InRange(4f, 8f), "about vg13's running speed");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallsBlockAndDiagonalsGoRound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var tiles = entMan.System<VgTileMovementSystem>();
            entMan.SpawnEntity("WallSolid", At(map.Grid, 1, 2));
            var human = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            var glide = TimeSpan.FromSeconds(0.1);

            Assert.That(tiles.Step(human, Direction.North, glide), Is.False, "a wall blocks");
            Assert.That(Pos(entMan, human), Is.EqualTo(new Vector2(1.5f, 1.5f)));

            // North is blocked, so north-east goes east, then north.
            Assert.That(tiles.Step(human, Direction.NorthEast, glide), "round the corner");
            Assert.That(Pos(entMan, human), Is.EqualTo(new Vector2(2.5f, 2.5f)));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BumpingADoorOpensIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid door = default, human = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            door = entMan.SpawnEntity("Airlock", At(map.Grid, 1, 2));
            // The test map has no power.
            entMan.GetComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(door).NeedsPower = false;
            human = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgTileMovementSystem>().Step(human, Direction.North, TimeSpan.FromSeconds(0.1)), Is.False, "the closed door is in the way");
            Assert.That(entMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Opening), "but bumping it opens it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SwapOnHelpPushOnHarm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid a = default, b = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            a = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            b = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 1));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            Assert.That(tiles.Step(a, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False, "the step itself is blocked");
            Assert.That(Pos(entMan, a), Is.EqualTo(new Vector2(2.5f, 1.5f)), "but both on help intent, they swap");
            Assert.That(Pos(entMan, b), Is.EqualTo(new Vector2(1.5f, 1.5f)));
        });

        // Not twice in the same tick.
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            entMan.System<VgCombatSystem>().SetIntent(a, VgIntent.Harm);
            entMan.System<VgTileMovementSystem>().Step(a, Direction.West, TimeSpan.FromSeconds(0.1));
            Assert.That(Pos(entMan, a), Is.EqualTo(new Vector2(2.5f, 1.5f)), "on harm intent you stay put");
            Assert.That(Pos(entMan, b), Is.EqualTo(new Vector2(0.5f, 1.5f)), "and push them a tile");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PushingAndPullingThings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid human = default, crate = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            human = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            crate = entMan.SpawnEntity("CrateGenericSteel", At(map.Grid, 2, 1));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False);
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(3.5f, 1.5f)), "bumping a crate pushes it");
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.FromSeconds(0.1)), "walk up to it");
            Assert.That(entMan.System<PullingSystem>().TryStartPull(human, crate), "and pull it");
            Assert.That(tiles.Step(human, Direction.West, TimeSpan.FromSeconds(0.1)));
            Assert.That(Pos(entMan, human), Is.EqualTo(new Vector2(1.5f, 1.5f)));
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(2.5f, 1.5f)), "it follows into the tile you left");
            Assert.That(tiles.Step(human, Direction.North, TimeSpan.FromSeconds(0.1)));
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(1.5f, 1.5f)), "round the corner too");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ATileMoverIsAsCloseAsItGetsOnTheSameTile()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var mob = entMan.SpawnEntity("MobHuman", At(map.Grid, 5, 1));
            var tiles = entMan.System<VgTileMovementSystem>();
            // NPC steering heads for points inside tiles; a tile mover only ever stops on the centre.
            Assert.That(tiles.OnSameTile(mob, new EntityCoordinates(map.Grid, 5.2f, 1.8f)), "a point on its tile");
            Assert.That(tiles.OnSameTile(mob, new EntityCoordinates(map.Grid, 6.1f, 1.8f)), Is.False, "the next tile");
        });

        await pair.CleanReturnAsync();
    }
}
