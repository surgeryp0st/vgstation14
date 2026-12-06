#nullable enable
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 tank storage unit (tank_dispenser.dm): it starts with ten of each tank (the oxygen one with no plasma), hands
///     out the last tank put in, and takes oxygen and plasma tanks back into their own racks.
/// </summary>
[TestFixture]
public sealed class VgTankDispenserTest
{
    [Test]
    public async Task DispensesAndTakesBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid full = default, oxygen = default, human = default;
        await server.WaitPost(() =>
        {
            full = entMan.SpawnEntity("VgTankDispenser", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            oxygen = entMan.SpawnEntity("VgTankDispenserOxygen", new EntityCoordinates(map.Grid, 1.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var sys = entMan.System<VgTankDispenserSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            Entity<VgTankDispenserComponent> f = (full, entMan.GetComponent<VgTankDispenserComponent>(full));
            Entity<VgTankDispenserComponent> o = (oxygen, entMan.GetComponent<VgTankDispenserComponent>(oxygen));
            Assert.That(sys.Count(f, false), Is.EqualTo(10));
            Assert.That(sys.Count(f, true), Is.EqualTo(10));
            Assert.That(sys.Count(o, false), Is.EqualTo(10));
            Assert.That(sys.Count(o, true), Is.EqualTo(0));
            Assert.That(sys.Take(o, human, true), Is.Null);

            // A plasma tank from one unit goes into the other's plasma rack.
            var tank = sys.Take(f, human, true);
            Assert.That(tank, Is.Not.Null);
            Assert.That(hands.IsHolding(human, tank), Is.True);
            Assert.That(sys.Count(f, true), Is.EqualTo(9));

            var ev = new InteractUsingEvent(human, tank!.Value, oxygen, entMan.GetComponent<TransformComponent>(oxygen).Coordinates);
            entMan.EventBus.RaiseLocalEvent(oxygen, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(sys.Count(o, true), Is.EqualTo(1));
            Assert.That(hands.IsHolding(human, tank), Is.False);

            // It comes back out first; the oxygen rack is full.
            Assert.That(sys.Take(o, human, true), Is.EqualTo(tank));
            var air = entMan.SpawnEntity("AirTankFilled", entMan.GetComponent<TransformComponent>(human).Coordinates);
            ev = new InteractUsingEvent(human, air, oxygen, entMan.GetComponent<TransformComponent>(oxygen).Coordinates);
            entMan.EventBus.RaiseLocalEvent(oxygen, ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(sys.Count(o, false), Is.EqualTo(10));
        });

        await pair.CleanReturnAsync();
    }
}
