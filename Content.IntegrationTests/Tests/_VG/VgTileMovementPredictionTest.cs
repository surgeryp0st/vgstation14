#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Movement;
using Content.Shared._VG.Movement;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     Walking with tile movement through real client input. Nothing spatial is predicted (docs/_VG/port-decisions.md):
///     the client never moves (or turns) its mob before the server does, so it never snaps back.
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
}
