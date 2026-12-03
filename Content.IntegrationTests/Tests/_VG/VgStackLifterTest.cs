#nullable enable
using Content.Server._VG.Fitness;
using Content.Shared._VG.Fitness;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 weight machine (fitness.dm): a click puts you in it for six lifts; nobody else can use it meanwhile; then it's
///     free again.
/// </summary>
[TestFixture]
public sealed class VgStackLifterTest
{
    [Test]
    public async Task SixLifts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid lifter = default, human = default, other = default;
        await server.WaitPost(() =>
        {
            lifter = entMan.SpawnEntity("VgStackLifter", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            other = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractHandEvent(human, lifter);
            entMan.EventBus.RaiseLocalEvent(lifter, ev);
            Assert.That(ev.Handled, Is.True);
            var comp = entMan.GetComponent<VgStackLifterComponent>(lifter);
            Assert.That(comp.User, Is.EqualTo(human));
            var xform = entMan.System<SharedTransformSystem>();
            Assert.That(xform.InRange(human, lifter, 0.1f), Is.True, "sat in it");
            Assert.That(entMan.System<VgStackLifterSystem>().Use((lifter, comp), other), Is.False, "in use");
        });

        await pair.RunSeconds(7);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgStackLifterComponent>(lifter);
            Assert.That(comp.User, Is.Null);
            Assert.That(comp.LiftsDone, Is.EqualTo(6));
        });

        await pair.CleanReturnAsync();
    }
}
