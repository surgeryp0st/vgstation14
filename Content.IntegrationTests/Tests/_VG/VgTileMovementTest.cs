#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Status;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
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

        await server.WaitRunTicks(pair.SecondsToTicks(29 / 30f));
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

    /// <summary>
    ///     Border objects (directional windows, windoors) stop only steps across their edge: a mob standing beside
    ///     them stays on its tile's centre, and walks along a row of them, on its own tiles or the next ones.
    /// </summary>
    [Test]
    [TestCase("VgWindowReinforcedDirectional")]
    [TestCase("VgWindoor")]
    public async Task BorderObjectsDontShoveOrBlockWalkingAlong(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var dirs = new[] { Direction.North, Direction.East, Direction.South, Direction.West };
        var humans = new List<(EntityUid Mob, Direction Along)>();

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var xforms = entMan.System<SharedTransformSystem>();
            // Per window direction, a row of them along their edge, a mob on the windows' tiles and one on the tiles
            // beside, each walking along the row.
            for (var i = 0; i < dirs.Length; i++)
            {
                var facing = dirs[i];
                var vertical = facing is Direction.East or Direction.West;
                var along = vertical ? Direction.North : Direction.East;
                var beside = facing.ToIntVec();
                var start = vertical ? new Vector2i(8 + i * 2, 1) : new Vector2i(1, 1 + i * 2);
                for (var n = 0; n < 6; n++)
                {
                    var tile = start + along.ToIntVec() * n;
                    var window = entMan.SpawnEntity(proto, At(map.Grid, tile.X, tile.Y));
                    xforms.SetLocalRotation(window, facing.ToAngle() - Direction.South.ToAngle());
                }
                humans.Add((entMan.SpawnEntity("MobHuman", At(map.Grid, start.X, start.Y)), along));
                humans.Add((entMan.SpawnEntity("MobHuman", At(map.Grid, start.X + beside.X, start.Y + beside.Y)), along));
            }
        });

        await server.WaitRunTicks(60);
        var starts = new List<Vector2>();
        await server.WaitPost(() =>
        {
            foreach (var (mob, along) in humans)
            {
                var pos = Pos(entMan, mob);
                starts.Add(pos);
                Assert.That(pos.X % 1, Is.EqualTo(0.5f).Within(0.001f), "not shoved off its tile's centre");
                Assert.That(pos.Y % 1, Is.EqualTo(0.5f).Within(0.001f), "not shoved off its tile's centre");
                Walk(entMan, mob, along);
            }
        });

        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < humans.Count; i++)
            {
                var moved = Pos(entMan, humans[i].Mob) - starts[i];
                Assert.That(moved.Length(), Is.GreaterThanOrEqualTo(2f), $"mob {i} walks along the {proto}s");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A closed windoor or directional window stops a step across its edge from either side, whichever way it faces
    ///     and wherever on the grid it stands (the edge itself is a rounding coin-flip against a thin fixture: the check
    ///     probes a little to each side of it).
    /// </summary>
    [Test]
    [TestCase("VgWindowReinforcedDirectional")]
    [TestCase("VgWindoor")]
    public async Task BorderObjectsBlockCrossingFromBothSides(string proto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var placed = new List<(Vector2i Tile, Direction Facing)>();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var xforms = entMan.System<SharedTransformSystem>();
            var dirs = new[] { Direction.North, Direction.East, Direction.South, Direction.West };
            for (var x = 1; x < 15; x += 3)
            for (var y = 1; y < 15; y += 3)
            {
                var facing = dirs[(x + y) / 3 % 4];
                var window = entMan.SpawnEntity(proto, At(map.Grid, x, y));
                xforms.SetLocalRotation(window, facing.ToAngle() - Direction.South.ToAngle());
                placed.Add((new Vector2i(x, y), facing));
            }
            mob = entMan.SpawnEntity("MobHuman", At(map.Grid, 0, 0));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            foreach (var (tile, facing) in placed)
            {
                var beyond = tile + facing.ToIntVec();
                Assert.That(tiles.Blocker(mob, map.Grid, tile, beyond), Is.Not.Null, $"{proto} at {tile} facing {facing}: out");
                Assert.That(tiles.Blocker(mob, map.Grid, beyond, tile), Is.Not.Null, $"{proto} at {tile} facing {facing}: in");
                var behind = tile - facing.ToIntVec();
                Assert.That(tiles.Blocker(mob, map.Grid, behind, tile), Is.Null, $"{proto} at {tile} facing {facing}: from behind");
            }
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

    /// <summary>
    ///     Animals are on help intent too (vg13 a_intent starts as help): you swap places with a monkey.
    /// </summary>
    [Test]
    public async Task SwapWithMonkeyOnHelp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid human = default, monkey = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            human = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            monkey = entMan.SpawnEntity("MobMonkey", At(map.Grid, 2, 1));
            entMan.RemoveComponent<Content.Server._VG.NPC.VgWanderComponent>(monkey);
        });
        await server.WaitRunTicks(30);

        // With the key held, as a player walks.
        await server.WaitPost(() => Walk(entMan, human, Direction.East, running: true));
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, human).X, Is.GreaterThanOrEqualTo(2.5f), "you step into the monkey's tile");
            Assert.That(Pos(entMan, monkey), Is.EqualTo(new Vector2(1.5f, 1.5f)), "and it into yours");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     SS14 drops a thing up to 1.5 tiles towards the pointer, which is a turf border. Whichever way it's dropped it
    ///     lands on a turf next to the dropper, so it can be picked up again (north and east it used to land on the
    ///     turf beyond).
    /// </summary>
    [Test]
    public async Task DroppedThingsStayInReach()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var hands = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
        var interaction = entMan.System<Content.Shared.Interaction.SharedInteractionSystem>();
        EntityUid human = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            human = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
        });
        await server.WaitRunTicks(1);

        foreach (var offset in new[] { new Vector2(0, 4), new Vector2(0, -4), new Vector2(4, 0), new Vector2(-4, 0), new Vector2(4, 4) })
        {
            await server.WaitAssertion(() =>
            {
                var item = entMan.SpawnEntity("Crowbar", At(map.Grid, 3, 3));
                Assert.That(hands.TryPickupAnyHand(human, item));
                Assert.That(hands.TryDrop(human, item, new EntityCoordinates(map.Grid, new Vector2(3.5f, 3.5f) + offset)));
                var at = Pos(entMan, item);
                Assert.That((at - new Vector2(3.5f, 3.5f)).Length(), Is.GreaterThan(1f), $"dropped towards {offset}");
                Assert.That(interaction.InRangeUnobstructed(human, item), Is.True, $"dropped towards {offset}, at {at}");
                entMan.DeleteEntity(item);
            });
        }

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

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            // vg13 Move_Pulled(): clicking a tile steps what you pull a tile towards it.
            var tiles = entMan.System<VgTileMovementSystem>();
            Assert.That(tiles.MovePulled(human, At(map.Grid, 2, 1)), "clicking a floor moves the crate");
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(2.5f, 1.5f)), "one tile, onto it");
            Assert.That(tiles.MovePulled(human, At(map.Grid, 1, 2)), Is.False, "not onto your own tile");
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(2.5f, 1.5f)));
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task BlockedPullBreaksAndBumpingPulledCrateBreaks()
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
            human = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 2));
            crate = entMan.SpawnEntity("CrateGenericSteel", At(map.Grid, 2, 2));
        });
        await server.WaitRunTicks(1);

        // Pushing your own pulled crate moves it 2 tiles away, breaking the pull immediately (vg13 get_dist > 1).
        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var pulling = entMan.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(human, crate));
            Assert.That(tiles.Step(human, Direction.West, TimeSpan.FromSeconds(0.1)), Is.False);
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(1.5f, 2.5f)));
            Assert.That(pulling.IsPulling(human), Is.False, "pushing a pulled crate out of reach lets go");
        });

        // A directional window blocking the pulled crate from following breaks the pull immediately.
        await server.WaitRunTicks(1);
        await server.WaitPost(() =>
        {
            entMan.System<SharedTransformSystem>().SetCoordinates(human, At(map.Grid, 5, 3));
            entMan.System<SharedTransformSystem>().SetCoordinates(crate, At(map.Grid, 5, 2));
            Assert.That(entMan.System<PullingSystem>().TryStartPull(human, crate));
            // Default WindowDirectional sits on the south edge of (5, 3), between human and crate.
            entMan.SpawnEntity("WindowDirectional", At(map.Grid, 5, 3));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var pulling = entMan.System<PullingSystem>();
            Assert.That(pulling.IsPulling(human), Is.True);
            Assert.That(tiles.Step(human, Direction.North, TimeSpan.FromSeconds(0.1)), Is.True);
            Assert.That(Pos(entMan, human), Is.EqualTo(new Vector2(5.5f, 4.5f)));
            Assert.That(Pos(entMan, crate), Is.EqualTo(new Vector2(5.5f, 2.5f)), "directional window blocks the crate");
            Assert.That(pulling.IsPulling(human), Is.False, "blocked pull out of reach breaks right away");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrabMovementSwapNeckGlideAndDownedRelease()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid grabber = default, victim = default, bystander = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            grabber = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
            victim = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 3));
            bystander = entMan.SpawnEntity("MobHuman", At(map.Grid, 6, 3));
            entMan.System<VgCombatSystem>().SetIntent(grabber, VgIntent.Grab);
            entMan.System<VgCombatSystem>().SetIntent(victim, VgIntent.Harm);
        });
        await server.WaitRunTicks(1);

        // Passive -> Aggressive grab: walking into the victim swaps places even on Grab/Harm intent with CanMove false.
        await server.WaitPost(() =>
        {
            var grab = entMan.System<VgGrabSystem>();
            Assert.That(grab.TryGrab(grabber, victim));
            Assert.That(grab.TryGrab(grabber, victim));
            Assert.That(grab.GetState(grabber, victim), Is.EqualTo(VgGrabState.Aggressive));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var grab = entMan.System<VgGrabSystem>();
            Assert.That(tiles.Step(grabber, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False, "bump swaps");
            Assert.That(Pos(entMan, grabber), Is.EqualTo(new Vector2(4.5f, 3.5f)), "grabber swapped onto victim's tile");
            Assert.That(Pos(entMan, victim), Is.EqualTo(new Vector2(3.5f, 3.5f)), "victim moved behind grabber");
            Assert.That(grab.GetState(grabber, victim), Is.EqualTo(VgGrabState.Aggressive), "grab stayed intact");
        });

        // Wait 1.1 s and upgrade to Neck grab: victim glides onto grabber's tile and follows every step (cardinal + diagonal + swap).
        await server.WaitRunTicks(70);
        await server.WaitAssertion(() =>
        {
            var grab = entMan.System<VgGrabSystem>();
            Assert.That(grab.TryGrab(grabber, victim));
            Assert.That(grab.GetState(grabber, victim), Is.EqualTo(VgGrabState.Neck));
            Assert.That(Pos(entMan, victim), Is.EqualTo(Pos(entMan, grabber)), "neck grab pulls victim onto grabber's tile");
            Assert.That(entMan.GetComponent<VgGlideComponent>(victim).Duration, Is.GreaterThan(TimeSpan.Zero), "victim glides onto grabber's tile");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var grab = entMan.System<VgGrabSystem>();
            Assert.That(tiles.Step(grabber, Direction.East, TimeSpan.FromSeconds(0.1)), Is.True);
            Assert.That(Pos(entMan, grabber), Is.EqualTo(new Vector2(5.5f, 3.5f)));
            Assert.That(Pos(entMan, victim), Is.EqualTo(new Vector2(5.5f, 3.5f)), "neck victim follows onto grabber's tile");

            // Swap with bystander on Help intent: neck victim moves onto the new tile with grabber.
            entMan.System<VgCombatSystem>().SetIntent(grabber, VgIntent.Help);
            Assert.That(tiles.Step(grabber, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False, "swap with bystander");
            Assert.That(Pos(entMan, grabber), Is.EqualTo(new Vector2(6.5f, 3.5f)));
            Assert.That(Pos(entMan, bystander), Is.EqualTo(new Vector2(5.5f, 3.5f)));
            Assert.That(Pos(entMan, victim), Is.EqualTo(new Vector2(6.5f, 3.5f)), "neck victim moves with grabber through a swap");

            // Diagonal step keeps neck victim on grabber's tile too.
            Assert.That(tiles.Step(grabber, Direction.NorthEast, TimeSpan.FromSeconds(0.1)), Is.True);
            Assert.That(Pos(entMan, grabber), Is.EqualTo(new Vector2(7.5f, 4.5f)));
            Assert.That(Pos(entMan, victim), Is.EqualTo(new Vector2(7.5f, 4.5f)));
            Assert.That(grab.GetState(grabber, victim), Is.EqualTo(VgGrabState.Neck));

            // Knocking down the grabber releases the grab immediately.
            entMan.System<VgStatusSystem>().Knockdown(grabber, 2);
            Assert.That(grab.GetState(grabber, victim), Is.Null, "downed grabber lets go");
            Assert.That(entMan.System<PullingSystem>().IsPulling(grabber), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OfficerSwapsWithOwnCuffedPrisoner()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid officer = default, prisoner = default, bystander = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            officer = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 2));
            prisoner = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 2));
            bystander = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
            entMan.System<VgCombatSystem>().SetIntent(prisoner, VgIntent.Harm);
            entMan.System<VgCombatSystem>().SetIntent(bystander, VgIntent.Harm);

            var cuffs = entMan.SpawnEntity("Handcuffs", At(map.Grid, 3, 2));
            var cuffable = entMan.GetComponent<CuffableComponent>(prisoner);
            Assert.That(entMan.System<SharedCuffableSystem>().TryAddNewCuffs(prisoner, officer, cuffs, cuffable), Is.True, "cuffing prisoner");
            Assert.That(entMan.System<SharedCuffableSystem>().IsCuffed((prisoner, cuffable)), Is.True, "prisoner is cuffed");
            Assert.That(entMan.System<PullingSystem>().TryStartPull(officer, prisoner), Is.True, "officer pulls prisoner");
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var pulling = entMan.System<PullingSystem>();

            // Bystander cannot push the cuffed prisoner south away from the officer.
            Assert.That(tiles.Step(bystander, Direction.South, TimeSpan.FromSeconds(0.1)), Is.False);
            Assert.That(Pos(entMan, prisoner), Is.EqualTo(new Vector2(3.5f, 2.5f)), "bystander cannot push restrained prisoner");

            // Officer can swap places with their own cuffed prisoner and keep pulling them.
            Assert.That(tiles.Step(officer, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False);
            Assert.That(Pos(entMan, officer), Is.EqualTo(new Vector2(3.5f, 2.5f)), "officer swaps with own prisoner");
            Assert.That(Pos(entMan, prisoner), Is.EqualTo(new Vector2(2.5f, 2.5f)));
            Assert.That(pulling.GetPulling(officer), Is.EqualTo(prisoner), "pull stays intact after swap");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CuffedGrabberLetsGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid grabber = default, victim = default, officer = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            grabber = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
            victim = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 3));
            officer = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 3));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgGrabSystem>().TryGrab(grabber, victim));
            var cuffs = entMan.SpawnEntity("Handcuffs", At(map.Grid, 3, 3));
            var cuffable = entMan.GetComponent<CuffableComponent>(grabber);
            Assert.That(entMan.System<SharedCuffableSystem>().TryAddNewCuffs(grabber, officer, cuffs, cuffable), Is.True);
        });

        // At the latest on the grabber's next Life() tick (2 s).
        await server.WaitRunTicks(130);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgGrabSystem>().GetState(grabber, victim), Is.Null, "a cuffed grabber lets go");
            Assert.That(entMan.System<PullingSystem>().IsPulling(grabber), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WalkingWithAKeyAlreadyHeldBreaksThePull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid puller = default, walker = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            puller = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
            walker = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 2));
        });
        await server.WaitRunTicks(1);
        await server.WaitPost(() => Walk(entMan, walker, Direction.North, running: false));
        await server.WaitRunTicks(1);

        // The pull starts with the key already down, so no new input event lets go of it.
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, walker), Is.EqualTo(new Vector2(4.5f, 3.5f)));
            Assert.That(entMan.System<PullingSystem>().TryStartPull(puller, walker));
        });

        var next = new Vector2(4.5f, 4.5f);
        for (var i = 0; i < 60 && Pos(entMan, walker) != next; i++)
        {
            await server.WaitRunTicks(1);
        }

        // Still next to the puller (diagonally), so only walking off can have broken it.
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, walker), Is.EqualTo(next));
            Assert.That(entMan.System<PullingSystem>().IsPulling(puller), Is.False, "walking off lets go");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpaceMovementAndDrift()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid floater = default, latticeWalker = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var mapSys = entMan.System<SharedMapSystem>();
            // A lattice walkway out to x = 15, the edge of the grid.
            var lattice = new Tile(tileDefs["Lattice"].TileId);
            for (var x = 10; x < 16; x++)
            {
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 14), lattice);
            }

            floater = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 3));
            latticeWalker = entMan.SpawnEntity("MobHuman", At(map.Grid, 14, 14));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var gravity = entMan.System<Content.Shared.Gravity.SharedGravitySystem>();

            // vg13 space turfs have no gravity, lattice included; lattice is something to push off.
            gravity.RefreshWeightless(latticeWalker);
            Assert.That(gravity.IsWeightless(latticeWalker), "lattice is zero-g");
            Assert.That(tiles.CanPushOff(latticeWalker), "lattice can be pushed off");

            // With the grid's gravity off, open floor has nothing to push off; a wall does.
            entMan.GetComponent<Content.Shared.Gravity.GravityComponent>(map.Grid).Enabled = false;
            gravity.RefreshWeightless(floater);
            Assert.That(gravity.IsWeightless(floater));
            Assert.That(tiles.CanPushOff(floater), Is.False, "nothing to push off");
            var wall = entMan.SpawnEntity("WallSolid", At(map.Grid, 2, 3));
            Assert.That(tiles.CanPushOff(floater), "a wall next to you");
            entMan.DeleteEntity(wall);

            // A step sets the drift: it carries on east, a tile every half second.
            Assert.That(tiles.Step(floater, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(Pos(entMan, floater), Is.EqualTo(new Vector2(4.5f, 3.5f)));
            Assert.That(entMan.GetComponent<VgTileMoverComponent>(floater).DriftDir, Is.EqualTo(Direction.East));

            // Off the end of the lattice, space is tiles too: whole squares, and no physics velocity.
            Assert.That(tiles.Step(latticeWalker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(tiles.Step(latticeWalker, Direction.East, TimeSpan.FromSeconds(0.1)));
            var xform = entMan.GetComponent<TransformComponent>(latticeWalker);
            Assert.That(xform.ParentUid, Is.Not.EqualTo(map.Grid.Owner), "off the grid");
            var transform = entMan.System<SharedTransformSystem>();
            var gridWorld = transform.GetWorldPosition(map.Grid.Owner);
            Assert.That(transform.GetWorldPosition(latticeWalker) - gridWorld, Is.EqualTo(new Vector2(16.5f, 14.5f)));
            Assert.That(entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(latticeWalker).LinearVelocity,
                Is.EqualTo(Vector2.Zero));
            // Next to the lattice it can push off, so it stops; a square further out it drifts.
            Assert.That(entMan.GetComponent<VgTileMoverComponent>(latticeWalker).DriftDir, Is.EqualTo(Direction.Invalid));
            Assert.That(tiles.Step(latticeWalker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(entMan.GetComponent<VgTileMoverComponent>(latticeWalker).DriftDir, Is.EqualTo(Direction.East));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(35 / 30f)); // a bit over 1 s
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, floater), Is.EqualTo(new Vector2(6.5f, 3.5f)), "two drift steps");
            var transform = entMan.System<SharedTransformSystem>();
            Assert.That(transform.GetWorldPosition(latticeWalker) - transform.GetWorldPosition(map.Grid.Owner),
                Is.EqualTo(new Vector2(19.5f, 14.5f)), "drifting through space a square at a time");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task VehiclesChairsAndConveyors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid wheelchair = default, chair = default, worker = default, belt = default;
        EntityUid rider = default, sitter = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            wheelchair = entMan.SpawnEntity("VehicleWheelchair", At(map.Grid, 2, 2));
            rider = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 2));
            chair = entMan.SpawnEntity("ChairOfficeDark", At(map.Grid, 2, 8));
            sitter = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 8));
            belt = entMan.SpawnEntity("ConveyorBelt", At(map.Grid, 10, 10));
            worker = entMan.SpawnEntity("MobHuman", At(map.Grid, 10, 10));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var buckle = entMan.System<Content.Shared.Buckle.SharedBuckleSystem>();
            Assert.That(entMan.HasComponent<VgTileMoverComponent>(wheelchair), "vehicles move the vg13 way");
            Assert.That(buckle.TryBuckle(rider, rider, wheelchair, popup: false));
            Assert.That(buckle.TryBuckle(sitter, sitter, chair, popup: false));

            // The wheelchair steps a tile and carries its rider.
            Assert.That(tiles.Step(wheelchair, Direction.East, TimeSpan.FromSeconds(0.5)));
            Assert.That(Pos(entMan, wheelchair), Is.EqualTo(new Vector2(3.5f, 2.5f)));
            Assert.That(entMan.GetComponent<TransformComponent>(rider).ParentUid, Is.EqualTo(wheelchair), "still riding");

            // Office chair: a sideways key swivels it, the way it faces scoots it, backwards keeps it facing.
            var xform = entMan.GetComponent<TransformComponent>(chair);
            var start = xform.LocalRotation.GetCardinalDir();
            var side = start == Direction.North || start == Direction.South ? Direction.East : Direction.North;
            tiles.OfficeChairMove(chair, entMan.GetComponent<VgTileMoverComponent>(chair), xform, side, false);
            Assert.That(xform.LocalRotation.GetCardinalDir(), Is.EqualTo(side), "swivelled");
            Assert.That(Pos(entMan, chair), Is.EqualTo(new Vector2(2.5f, 8.5f)), "without moving");

            // The conveyor, switched on, steps whoever stands on it.
            var conveyor = entMan.GetComponent<Content.Shared.Conveyor.ConveyorComponent>(belt);
            conveyor.State = Content.Shared.Conveyor.ConveyorState.Forward;
            conveyor.Powered = true;
        });

        await server.WaitRunTicks(50); // a bit over 1.4 s: two conveyor steps
        await server.WaitAssertion(() =>
        {
            var moved = Pos(entMan, worker) - new Vector2(10.5f, 10.5f);
            Assert.That(moved.Length(), Is.EqualTo(1f).Within(0.01f), "stepped off the one-tile belt after one step");
            Assert.That(moved.X == 0 || moved.Y == 0, "a whole tile, straight");
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task SpaceCarriesOnTheGridsTiles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid walker = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            // A station turned 30 degrees in the world.
            entMan.System<SharedTransformSystem>().SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(30));
            walker = entMan.SpawnEntity("MobHuman", At(map.Grid, 15, 5));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            var transform = entMan.System<SharedTransformSystem>();
            var toGrid = transform.GetInvWorldMatrix(map.Grid.Owner);
            Vector2 OnGridTiles() => Vector2.Transform(transform.GetWorldPosition(walker), toGrid);

            // East is the station's east, off its edge and on along its rows.
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(entMan.GetComponent<TransformComponent>(walker).ParentUid, Is.Not.EqualTo(map.Grid.Owner), "in space");
            var p1 = OnGridTiles();
            Assert.That(p1.X, Is.EqualTo(16.5f).Within(0.001f));
            Assert.That(p1.Y, Is.EqualTo(5.5f).Within(0.001f));
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            var p2 = OnGridTiles();
            Assert.That(p2.X, Is.EqualTo(17.5f).Within(0.001f));
            Assert.That(p2.Y, Is.EqualTo(5.5f).Within(0.001f));

            // And back onto the station's own tile.
            Assert.That(tiles.Step(walker, Direction.West, TimeSpan.FromSeconds(0.1)));
            Assert.That(tiles.Step(walker, Direction.West, TimeSpan.FromSeconds(0.1)));
            Assert.That(entMan.GetComponent<TransformComponent>(walker).ParentUid, Is.EqualTo(map.Grid.Owner), "back aboard");
            Assert.That(Pos(entMan, walker), Is.EqualTo(new Vector2(15.5f, 5.5f)));
        });

        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task FloatingOntoARotatedGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid walker = default, wall = default;
        Entity<MapGridComponent> other = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var mapSys = entMan.System<SharedMapSystem>();
            var transform = entMan.System<SharedTransformSystem>();

            // A second grid a few tiles east, turned 20 degrees.
            other = mapSys.CreateGridEntity(map.MapId);
            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                mapSys.SetTile(other, new Vector2i(x, y), plating);
            }
            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(other);
            gravity.Inherent = true;
            gravity.Enabled = true;
            var gridOrigin = transform.GetWorldPosition(map.Grid.Owner);
            transform.SetWorldPositionRotation(other.Owner, gridOrigin + new Vector2(20, 3), Angle.FromDegrees(20));

            walker = entMan.SpawnEntity("MobHuman", At(map.Grid, 15, 5));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            // Off the edge, then a square on, out of reach of anything: drifting east.
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
        });

        // It drifts until it's next to the other grid, and stops there.
        await server.WaitRunTicks(30 * 4);
        await server.WaitAssertion(() =>
        {
            var tiles = entMan.System<VgTileMovementSystem>();
            Assert.That(entMan.GetComponent<VgTileMoverComponent>(walker).DriftDir, Is.EqualTo(Direction.Invalid), "stopped");
            Assert.That(entMan.GetComponent<TransformComponent>(walker).ParentUid, Is.Not.EqualTo(other.Owner), "short of it");
            Assert.That(tiles.CanPushOff(walker), "next to it");

            // Its walls block like any grid's: find the tile a step east would land on, and wall it.
            var transform = entMan.System<SharedTransformSystem>();
            var ahead = transform.GetWorldPosition(walker) + transform.GetWorldRotation(map.Grid.Owner).RotateVec(new Vector2(1, 0));
            var mapSys = entMan.System<SharedMapSystem>();
            var landing = mapSys.WorldToTile(other, other.Comp, ahead);
            wall = entMan.SpawnEntity("WallSolid", mapSys.ToCenterCoordinates(other, landing, other.Comp));
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)), Is.False, "the wall is in the way");
            entMan.DeleteEntity(wall);

            // Without it, the step lands on the centre of that tile, aboard the other grid.
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            var xform = entMan.GetComponent<TransformComponent>(walker);
            Assert.That(xform.ParentUid, Is.EqualTo(other.Owner), "aboard");
            Assert.That(xform.LocalPosition, Is.EqualTo(new Vector2(landing.X + 0.5f, landing.Y + 0.5f)));

            // And walks its rows from there: east is its east now.
            Assert.That(entMan.GetComponent<VgTileMoverComponent>(walker).LastMove, Is.EqualTo(Direction.East));
            Assert.That(tiles.Step(walker, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(xform.LocalPosition, Is.EqualTo(new Vector2(landing.X + 1.5f, landing.Y + 0.5f)));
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
