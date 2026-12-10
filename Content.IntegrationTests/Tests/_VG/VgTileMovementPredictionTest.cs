#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Movement;
using Content.Shared._VG.Movement;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     Walking with tile movement through real client input. The client never moves (or turns) its mob's transform
///     before the server does, so it never snaps back; own-step prediction (vg.step_prediction) only draws it ahead.
/// </summary>
[TestFixture]
[TestOf(typeof(VgTileMovementSystem))]
public sealed class VgTileMovementPredictionTest : MovementTest
{
    protected override int Tiles => 20;

    [Test]
    public async Task WalkingDoesNotRubberBand()
    {
        var clientX = new List<float>();
        var log = new List<string>();

        // The corridor is one tile wide with space either side, so its air keeps venting and vg13 airflow (on with space
        // wind) would throw the mob mid-walk.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));

        await SetMovementKey(DirectionFlag.North, BoundKeyState.Down);
        var turns = new List<string>();
        for (var t = 0; t < 4; t++)
        {
            await RunTicks(1);
            turns.Add($"tick {t}: client {CEntMan.GetComponent<TransformComponent>(CPlayer).LocalRotation.GetCardinalDir()} server {SEntMan.GetComponent<TransformComponent>(SPlayer).LocalRotation.GetCardinalDir()}");
        }
        TestContext.Out.WriteLine(string.Join("; ", turns));
        Assert.That(CEntMan.GetComponent<TransformComponent>(CPlayer).LocalRotation.GetCardinalDir(), Is.EqualTo(Direction.North),
            "the mob turns: " + string.Join("; ", turns));
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Up);
        await RunTicks(10);

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var i = 0; i < 90; i++)
        {
            await RunTicks(1);
            var c = CEntMan.GetComponent<TransformComponent>(CPlayer).LocalPosition.X;
            var s = SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
            var cTile = CEntMan.GetComponent<VgTileMoverComponent>(CPlayer);
            var sTile = SEntMan.GetComponent<VgTileMoverComponent>(SPlayer);
            var cSpeed = CEntMan.GetComponent<MovementSpeedModifierComponent>(CPlayer).CurrentSprintSpeed;
            var sSpeed = SEntMan.GetComponent<MovementSpeedModifierComponent>(SPlayer).CurrentSprintSpeed;
            var sVel = SEntMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(SPlayer).LinearVelocity;
            var sComps = string.Join(",", SEntMan.GetComponents(SPlayer).Select(x => x.GetType().Name)
                .Where(n => n.Contains("Thrown") || n.Contains("Slid") || n.Contains("Knock") || n.Contains("Stun") || n.Contains("Slip") || n.Contains("Airflow") || n.Contains("Pull")));
            Assert.That(c, Is.LessThanOrEqualTo(s + 0.01f), $"tick {i}: the client moved its mob ahead of the server");
            log.Add($"tick {i}: client x={c:0.00} next={cTile.NextMove.TotalSeconds:0.000} speed={cSpeed:0.00} | server x={s:0.00} next={sTile.NextMove.TotalSeconds:0.000} speed={sSpeed:0.00} vel={sVel} [{sComps}]");
            clientX.Add(c);
        }
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        var snaps = new List<string>();
        for (var i = 1; i < clientX.Count; i++)
        {
            if (clientX[i] < clientX[i - 1] - 0.01f)
                snaps.Add($"{log[i - 1]}\n  -> {log[i]}");
        }

        TestContext.Out.WriteLine(string.Join("\n", log));
        Assert.That(snaps, Is.Empty, "the client snapped back:\n" + string.Join("\n", snaps));
    }
    [Test]
    public async Task DraggedBodyDoesNotJitter()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));

        // Someone knocked down on the tile behind (west of) the player, being dragged east.
        var body = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(PlayerCoords).Offset(new System.Numerics.Vector2(-1, 0)));
        await Server.WaitPost(() =>
        {
            SEntMan.System<Content.Shared._VG.Status.VgStatusSystem>().Paralyse(body, 100);
            Assert.That(SEntMan.System<Content.Shared.Movement.Pulling.Systems.PullingSystem>().TryStartPull(SPlayer, body));
        });
        await RunTicks(5);

        var cBody = CEntMan.GetEntity(SEntMan.GetNetEntity(body));
        var xs = new List<float>();
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var i = 0; i < 60; i++)
        {
            await RunTicks(1);
            xs.Add(CEntMan.GetComponent<TransformComponent>(cBody).LocalPosition.X);
        }
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        var back = new List<string>();
        for (var i = 1; i < xs.Count; i++)
        {
            if (xs[i] < xs[i - 1] - 0.01f)
                back.Add($"tick {i}: {xs[i - 1]:0.00} -> {xs[i]:0.00}");
        }

        Assert.That(xs[^1], Is.GreaterThan(xs[0] + 2), "it was dragged along");
        Assert.That(back, Is.Empty, "the dragged body went backwards on the client:\n" + string.Join("\n", back));
    }

    /// <summary>
    ///     vg13 client/MoveKey(): living mobs don't walk diagonally. Of two opposite keys the newest wins; of two
    ///     perpendicular ones, north or south.
    /// </summary>
    [Test]
    public async Task HeldKeysMakeOneCardinalDirection()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        float X() => SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
        float Y() => SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.Y;

        // East, then west pressed too: west wins while both are held.
        var x0 = X();
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(15);
        var x1 = X();
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Down);
        await RunTicks(15);
        var x2 = X();
        await SetMovementKey(DirectionFlag.West, BoundKeyState.Up);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(10);
        Assert.Multiple(() =>
        {
            Assert.That(x1, Is.GreaterThan(x0), "walked east");
            Assert.That(x2, Is.LessThan(x1), "the newer key, west, won");
        });

        // East and north held: north wins, so no step east and no diagonal.
        var before = (X(), Y());
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Down);
        await RunTicks(15);
        var after = (X(), Y());
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Up);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        Assert.Multiple(() =>
        {
            Assert.That(after.Item1, Is.EqualTo(before.Item1).Within(0.01f), "no step east");
            Assert.That(after.Item2, Is.GreaterThan(before.Item2), "went north");
        });
    }

    /// <summary>
    ///     Own-step prediction: the client guesses its own steps on the tick it presses the key, the server makes the
    ///     same ones, and the guess is never wrong on a clear floor or against a wall.
    /// </summary>
    [Test]
    public async Task OwnStepsArePredicted()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        var prediction = CEntMan.System<Content.Client._VG.Movement.VgStepPredictionSystem>();
        var glide = CEntMan.System<Content.Client._VG.Movement.VgGlideSystem>();
        await Client.WaitPost(() => Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.StepPrediction, true));

        float? predictedTo = null;
        async Task Tick()
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                glide.FrameUpdate(0);
                predictedTo ??= prediction.PredictedTo?.X;
            });
        }

        // Walking east along a clear floor, into the wall at its end (Tiles east of the start).
        var start = SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        var trace = new List<string>();
        for (var i = 0; i < 6 && predictedTo == null; i++)
        {
            await Tick();
            trace.Add($"{i}: client tick {Client.Timing.CurTick} server {SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X:0.00} predicted {predictedTo}");
        }
        TestContext.Out.WriteLine(string.Join("; ", trace));
        Assert.That(predictedTo, Is.Not.Null, "a step was guessed: " + string.Join("; ", trace));
        Assert.That(predictedTo!.Value, Is.EqualTo(start + 1).Within(0.01f), "a tile east");

        for (var i = 0; i < 400; i++)
        {
            await Tick();
        }
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        // Guessed steps are drawn on the real clock, which the test's ticks outrun: let them finish.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (prediction.Predicting && stopwatch.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Tick();
            await Task.Delay(20);
        }

        var end = SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
        Assert.Multiple(() =>
        {
            Assert.That(end, Is.EqualTo(start + Tiles - 1).Within(0.01f), "walked up to the wall");
            Assert.That(prediction.Corrections, Is.Zero, "no guess was wrong");
            Assert.That(prediction.Predicting, Is.False, "every guessed step was confirmed");
        });
    }

    /// <summary>
    ///     Something the client can't know about in the way (here, a wall only the server has yet): the guess is wrong,
    ///     the mob is drawn back where the server has it, and prediction goes on after.
    /// </summary>
    [Test]
    public async Task WrongGuessIsCorrected()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        var prediction = CEntMan.System<Content.Client._VG.Movement.VgStepPredictionSystem>();
        var glide = CEntMan.System<Content.Client._VG.Movement.VgGlideSystem>();
        await Client.WaitPost(() => Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.StepPrediction, true));

        async Task Tick()
        {
            await RunTicks(1);
            await Client.WaitPost(() => glide.FrameUpdate(0));
        }

        // The wall goes up on the server and the key goes down in the same tick: the client guesses the step before
        // it hears of the wall.
        var start = SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
        await Server.WaitPost(() => SEntMan.SpawnEntity(WallPrototype, SEntMan.GetCoordinates(PlayerCoords).Offset(new System.Numerics.Vector2(1, 0))));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var i = 0; i < 30; i++)
        {
            await Tick();
        }
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        for (var i = 0; i < 30; i++)
        {
            await Tick();
        }

        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X, Is.EqualTo(start).Within(0.01f));
            Assert.That(prediction.Predicting, Is.False);
            Assert.That(CEntMan.GetComponent<VgGlideComponent>(CPlayer).WorldOffset.X, Is.EqualTo(0).Within(0.01f),
                "drawn where the server has it");
        });
        TestContext.Out.WriteLine($"corrections: {prediction.Corrections}");
    }

    /// <summary>
    ///     Input buffering: a key tapped during the move delay, and let go of before it ends, is still the next step.
    /// </summary>
    [Test]
    public async Task TapDuringMoveDelayIsBuffered()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        float X() => SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X;
        var start = X();

        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(1);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(2);
        Assert.That(X(), Is.EqualTo(start + 1).Within(0.01f), "one step");
        Assert.That(Server.Timing.CurTime, Is.LessThan(SEntMan.GetComponent<VgTileMoverComponent>(SPlayer).NextMove), "still in the move delay");

        // Tapped and let go of within the delay.
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(1);
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(Pair.SecondsToTicks(1));
        Assert.That(X(), Is.EqualTo(start + 2).Within(0.01f), "the tap was the next step");

        // A key held across a step and let go of isn't kept: the mob stops.
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        await RunTicks(3);
        var held = X();
        Assert.That(held, Is.EqualTo(start + 3).Within(0.01f));
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);
        await RunTicks(Pair.SecondsToTicks(1));
        Assert.That(X(), Is.EqualTo(held).Within(0.01f), "no step after letting go");
    }

    /// <summary>
    ///     Walking into a mob is the server's to settle (a push or a swap): it isn't guessed, so it's never a wrong
    ///     guess the mob is drawn back from.
    /// </summary>
    [TestCase("MobMouse")]
    [TestCase("MobHuman")]
    [TestCase("CrateGenericSteel")]
    public async Task BumpingAMobIsNotGuessed(string proto)
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        var prediction = CEntMan.System<Content.Client._VG.Movement.VgStepPredictionSystem>();
        var glide = CEntMan.System<Content.Client._VG.Movement.VgGlideSystem>();
        await Client.WaitPost(() => Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.StepPrediction, true));

        await SpawnEntity(proto, SEntMan.GetCoordinates(PlayerCoords).Offset(new System.Numerics.Vector2(2, 0)));
        await RunTicks(5);

        var trace = new List<string>();
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Down);
        for (var i = 0; i < Pair.SecondsToTicks(3); i++)
        {
            await RunTicks(1);
            await Client.WaitPost(() => glide.FrameUpdate(0));
            trace.Add($"{i}: server {SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition.X:0.00} guess {prediction.PredictedTo?.X:0.00} corrections {prediction.Corrections}");
        }
        await SetMovementKey(DirectionFlag.East, BoundKeyState.Up);

        Assert.That(prediction.Corrections, Is.Zero, "no wrong guess: " + string.Join("; ", trace));
    }

    /// <summary>
    ///     Tapping a turn while walking takes one step that way, whichever way the walk goes (vg13 lets north or
    ///     south win, so a turn tapped while walking north was lost), even a tap let go of before the step, and the
    ///     guesses match the server's steps.
    /// </summary>
    [TestCase(DirectionFlag.North, DirectionFlag.East)]
    [TestCase(DirectionFlag.East, DirectionFlag.North)]
    public async Task TappedTurnWhileWalking(DirectionFlag walk, DirectionFlag turn)
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        // The corridor runs east-west with space either side: floor a block to walk north on too, or the mob walks
        // off into space, drifts and can't turn.
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        for (var x = -1; x <= 4; x++)
        for (var y = -1; y <= 8; y++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new System.Numerics.Vector2(x, y))), MapData.Grid);
        await AddAtmosphere();
        await RunTicks(10);
        var prediction = CEntMan.System<Content.Client._VG.Movement.VgStepPredictionSystem>();
        var glide = CEntMan.System<Content.Client._VG.Movement.VgGlideSystem>();
        await Client.WaitPost(() => Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.StepPrediction, true));
        System.Numerics.Vector2 Pos() => SEntMan.GetComponent<TransformComponent>(SPlayer).LocalPosition;
        async Task Ticks(int n)
        {
            for (var i = 0; i < n; i++)
            {
                await RunTicks(1);
                await Client.WaitPost(() => glide.FrameUpdate(0));
            }
        }

        var start = Pos();
        await SetMovementKey(walk, BoundKeyState.Down);
        await Ticks(3);
        // Tapped for two ticks, during the move delay.
        await SetMovementKey(turn, BoundKeyState.Down);
        await Ticks(2);
        await SetMovementKey(turn, BoundKeyState.Up);
        await Ticks(Pair.SecondsToTicks(0.3f));
        await SetMovementKey(walk, BoundKeyState.Up);
        await Ticks(Pair.SecondsToTicks(1));

        var moved = Pos() - start;
        var turnAxis = turn == DirectionFlag.East ? moved.X : moved.Y;
        Assert.Multiple(() =>
        {
            Assert.That(turnAxis, Is.EqualTo(1).Within(0.01f), $"one step {turn}: moved {moved}");
            Assert.That(prediction.Corrections, Is.Zero, "no wrong guess");
        });
    }

    /// <summary>
    ///     Stepping off the grid into space (the user, 2026-12-09: "rewinds and warps you diagonal and through walls"):
    ///     where the mob is drawn moves steadily the way it went, frame by frame, never back or sideways.
    /// </summary>
    [Test]
    public async Task SteppingIntoSpaceIsDrawnSmoothly([Values(true, false)] bool predict, [Values(0, 2)] int lattice, [Values(0, 90)] int turned)
    {
        // A station isn't at the world's origin, and may be turned.
        await Server.WaitPost(() =>
        {
            var grid = MapData.Grid.Owner;
            Transform.SetWorldPositionRotation(grid, new System.Numerics.Vector2(37.3f, -12.6f), Angle.FromDegrees(turned));
        });
        await RunTicks(5);
        // A lattice walkway out from the floor (weightless, a grid tile), then open space.
        var pCoords = SEntMan.GetCoordinates(PlayerCoords);
        for (var i = 1; i <= lattice; i++)
            await SetTile("Lattice", SEntMan.GetNetCoordinates(pCoords.Offset(new System.Numerics.Vector2(0, i))), MapData.Grid);
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        await Client.WaitPost(() => Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.StepPrediction, predict));
        var glide = CEntMan.System<Content.Client._VG.Movement.VgGlideSystem>();
        var xforms = CEntMan.System<SharedTransformSystem>();

        var drawn = new List<(System.Numerics.Vector2 Pos, string Note)>();
        async Task Frame()
        {
            await RunTicks(1);
            await Task.Delay(16);
            await Client.WaitPost(() =>
            {
                glide.FrameUpdate(0.016f);
                var xform = CEntMan.GetComponent<TransformComponent>(CPlayer);
                var pos = xforms.GetWorldPosition(xform) + glide.DrawOffset(CPlayer);
                var prediction = CEntMan.System<Content.Client._VG.Movement.VgStepPredictionSystem>();
                drawn.Add((pos, $"parent {xform.ParentUid} local {xform.LocalPosition} server {Transform.GetWorldPosition(SPlayer)} predicting {prediction.Predicting} to {prediction.PredictedTo} corrections {prediction.Corrections}"));
            });
        }

        await SetMovementKey(DirectionFlag.North, BoundKeyState.Down);
        for (var i = 0; i < 90; i++)
            await Frame();
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Up);
        for (var i = 0; i < 60; i++)
            await Frame();

        // In the grid's frame: north on the grid.
        var gridRot = Angle.FromDegrees(turned);
        for (var i = 0; i < drawn.Count; i++)
            drawn[i] = ((-gridRot).RotateVec(drawn[i].Pos), drawn[i].Note);
        var bad = new List<string>();
        for (var i = 1; i < drawn.Count; i++)
        {
            var d = drawn[i].Pos - drawn[i - 1].Pos;
            if (MathF.Abs(d.X) > 0.01f || d.Y < -0.01f || d.Y > 0.5f)
                bad.Add($"{i}: {drawn[i - 1].Pos} -> {drawn[i].Pos} ({drawn[i].Note})");
        }

        if (bad.Count > 0)
        {
            for (var i = 0; i < Math.Min(drawn.Count, 40); i++)
                TestContext.Out.WriteLine($"frame {i}: {drawn[i].Pos} {drawn[i].Note}");
        }
        var start = drawn[0].Pos;
        var end = drawn[^1].Pos;
        TestContext.Out.WriteLine($"from {start} to {end}");
        Assert.That(end.Y - start.Y, Is.GreaterThan(lattice + 1.5f), "went out into space");
        Assert.That(bad, Is.Empty, "drawn jumping: " + string.Join(" | ", bad.Take(20)));
    }

    /// <summary>
    ///     A z-level grid (dmm2map --zlevel: every square a tile, space being VgSpace, as BYOND has it): stepping off the
    ///     floor drifts on across the space squares on the grid, plain space is nothing to push off, the drift ends at
    ///     the z-level's edge, and a tile taken away leaves space, not a hole.
    /// </summary>
    [Test]
    public async Task ZLevelSpaceIsTiles()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Content.Shared.CCVar.CCVars.SpaceWind, false));
        var grid = MapData.Grid;
        var maps = Server.System<SharedMapSystem>();
        var space = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["VgSpace"].TileId);
        await Server.WaitPost(() =>
        {
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -Tiles; x <= Tiles; x++)
            {
                for (var y = -4; y <= 4; y++)
                {
                    if (!maps.TryGetTileRef(grid, grid.Comp, new Vector2i(x, y), out var tile) || tile.Tile.IsEmpty)
                        tiles.Add((new Vector2i(x, y), space));
                }
            }
            maps.SetTiles(grid, grid.Comp, tiles);
            SEntMan.AddComponent<VgZLevelComponent>(grid);
        });
        await RunTicks(5);

        // Out north off the floor (pushing off it while it's in reach), then the drift carries on.
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Down);
        await RunTicks(Server.Timing.TickRate);
        await SetMovementKey(DirectionFlag.North, BoundKeyState.Up);
        await RunTicks(Server.Timing.TickRate * 4);

        var xform = SEntMan.GetComponent<TransformComponent>(SPlayer);
        var at = maps.LocalToTile(grid, grid.Comp, xform.Coordinates);
        Assert.Multiple(() =>
        {
            Assert.That(xform.GridUid, Is.EqualTo(grid.Owner), "still on the z-level's grid");
            Assert.That(xform.ParentUid, Is.EqualTo(grid.Owner));
            Assert.That(at.Y, Is.EqualTo(4), "drifted to the z-level's edge and stopped there");
            Assert.That(Server.System<Content.Shared.Gravity.SharedGravitySystem>().IsWeightless(SPlayer), "weightless over space");
        });

        // Nothing to push off out here.
        await SetMovementKey(DirectionFlag.South, BoundKeyState.Down);
        await RunTicks(Server.Timing.TickRate);
        await SetMovementKey(DirectionFlag.South, BoundKeyState.Up);
        Assert.That(maps.LocalToTile(grid, grid.Comp, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates), Is.EqualTo(at),
            "plain space is nothing to push off");

        // A floor taken away leaves space.
        await Server.WaitPost(() => maps.SetTile(grid, grid.Comp, new Vector2i(2, 0), Tile.Empty));
        await RunTicks(1);
        Assert.That(maps.GetTileRef(grid, grid.Comp, new Vector2i(2, 0)).Tile, Is.EqualTo(space));
    }
}
