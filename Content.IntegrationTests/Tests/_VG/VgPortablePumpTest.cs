#nullable enable
using Content.Server._VG.Atmos;
using Content.Shared._VG.Atmos;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Containers.ItemSlots;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 portable air pump (pump.dm): siphoning pulls in enough to reach the target pressure in one machinery tick; releasing
///     lets out at most 300 L of its own air a tick, up to the target pressure outside.
/// </summary>
[TestFixture]
public sealed class VgPortablePumpTest
{
    [Test]
    public async Task SiphonsFromItsHoldingTank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid pump = default, tank = default;
        await server.WaitPost(() =>
        {
            pump = entMan.SpawnEntity("VgPortablePump", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            tank = entMan.SpawnEntity("OxygenTankFilled", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(5);

        float tankBefore = 0;
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgPortablePumpComponent>(pump);
            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(pump, comp.TankSlot, tank, null), Is.True);
            tankBefore = entMan.GetComponent<GasTankComponent>(tank).Air.TotalMoles;
            comp.On = true;
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgPortablePumpComponent>(pump);
            // A hand tank holds far less than 2000 L at 100 kPa: the pump empties it.
            Assert.That(comp.Air.GetMoles(Gas.Oxygen), Is.EqualTo(tankBefore).Within(0.01f));
            Assert.That(entMan.GetComponent<GasTankComponent>(tank).Air.TotalMoles, Is.LessThan(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReleasesAtMostItsThroughput()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var system = entMan.System<VgPortablePumpSystem>();
            var pump = new VgPortablePumpComponent { Out = true, TargetPressure = 1000f };
            pump.Air.AdjustMoles(Gas.Nitrogen, 2000f);
            var room = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };

            var before = pump.Air.TotalMoles;
            system.Pump(pump, room);
            // 300 of its 2000 litres.
            Assert.That(room.TotalMoles, Is.EqualTo(before * 300f / 2000f).Within(0.01f));

            // Short of the target, it stops there.
            pump.TargetPressure = 50f;
            var room2 = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            system.Pump(pump, room2);
            Assert.That(room2.Pressure, Is.EqualTo(50f).Within(0.5f));
        });

        await pair.CleanReturnAsync();
    }
}
