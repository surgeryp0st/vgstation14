using System.Numerics;
using Content.Server._VG.DoAfter;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's do_after() as one call with a callback.</summary>
[TestFixture]
[TestOf(typeof(VgDoAfterSystem))]
public sealed class VgDoAfterTest
{
    [Test]
    public async Task RunsTheCallbackOnceWhenTheTimeIsUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        var done = 0;
        var cancelled = 0;
        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var target = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(entMan.System<VgDoAfterSystem>().Start(user, 1, target, () => done++, cancelled: () => cancelled++));
            Assert.That(done, Is.Zero, "not yet");
        });

        await server.WaitRunTicks((int) (server.Timing.TickRate * 0.5f));
        Assert.That(done, Is.Zero, "still not yet");

        await server.WaitRunTicks((int) (server.Timing.TickRate * 2));
        Assert.Multiple(() =>
        {
            Assert.That(done, Is.EqualTo(1));
            Assert.That(cancelled, Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MovingInterruptsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        var done = 0;
        var cancelled = 0;
        EntityUid user = default;
        await server.WaitAssertion(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var target = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(entMan.System<VgDoAfterSystem>().Start(user, 2, target, () => done++, cancelled: () => cancelled++));
        });

        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
        {
            entMan.System<SharedTransformSystem>().SetCoordinates(user, map.GridCoords.Offset(new Vector2(1, 0)));
        });

        await server.WaitRunTicks((int) (server.Timing.TickRate * 3));
        Assert.Multiple(() =>
        {
            Assert.That(done, Is.Zero, "vg13 do_after(): the user's loc changed");
            Assert.That(cancelled, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NoDelayFinishesAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var done = 0;
            Assert.That(entMan.System<VgDoAfterSystem>().Start(user, 0, null, () => done++));
            Assert.That(done, Is.EqualTo(1), "vg13 do_after(): delay <= 0 returns TRUE straight away");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheSameActionTwiceStopsItAndOthersRunBesideIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        var same = new int[2];
        var sameCancelled = 0;
        var other = 0;
        await server.WaitAssertion(() =>
        {
            var doAfter = entMan.System<VgDoAfterSystem>();
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var target = entMan.SpawnEntity("MobHuman", map.GridCoords);

            // The same place in the code is the same action: SS14's rule is that asking again stops it.
            var started = new bool[2];
            for (var i = 0; i < 2; i++)
            {
                var index = i;
                started[i] = doAfter.Start(user, 1, target, () => same[index]++, cancelled: () => sameCancelled++);
            }

            Assert.That(started, Is.EqualTo(new[] { true, false }));

            // Another action on the same target at the same time is not a duplicate.
            Assert.That(doAfter.Start(user, 1, target, () => other++));
            // Nor is the same code with a key of its own.
            Assert.That(doAfter.Start(user, 1, target, () => other++, key: "named"));
        });

        await server.WaitRunTicks((int) (server.Timing.TickRate * 2));
        Assert.Multiple(() =>
        {
            Assert.That(same, Is.EqualTo(new[] { 0, 0 }));
            Assert.That(sameCancelled, Is.EqualTo(1), "the first was stopped; the second never started");
            Assert.That(other, Is.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }
}
