#nullable enable
using Content.Server._VG.Toys;
using Content.Shared._VG.Toys;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 balloons (toys.dm): a human blows one up with their breath (carbon dioxide); one blown up from an oxygen
///     tank holds an atmosphere of oxygen, taken out of the tank.
/// </summary>
[TestFixture]
public sealed class VgBalloonTest
{
    [Test]
    public async Task Inflate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgBalloonSystem>();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var balloon = entMan.SpawnEntity("VgBalloon", map.GridCoords);
            Assert.That(entMan.GetComponent<VgBalloonComponent>(balloon).Color, Is.Not.Null);
            var blown = sys.Inflate((balloon, entMan.GetComponent<VgBalloonComponent>(balloon)), human, null);
            Assert.That(blown, Is.Not.Null);
            var breath = sys.Air(blown!.Value)!;
            Assert.That(breath.GetMoles(Gas.CarbonDioxide), Is.EqualTo(0.5f).Within(0.01f));

            var glove = entMan.SpawnEntity("VgBalloonGlove", map.GridCoords);
            var tank = new GasMixture(70f) { Temperature = Atmospherics.T20C };
            tank.AdjustMoles(Gas.Oxygen, 50f);
            var before = tank.TotalMoles;
            var fromTank = sys.Inflate((glove, entMan.GetComponent<VgBalloonComponent>(glove)), null, tank);
            var air = sys.Air(fromTank!.Value)!;
            Assert.That(air.Pressure, Is.EqualTo(Atmospherics.OneAtmosphere).Within(1f));
            Assert.That(tank.TotalMoles, Is.EqualTo(before - air.TotalMoles).Within(0.01f));
            Assert.That(entMan.GetComponent<MetaDataComponent>(fromTank.Value).EntityPrototype!.ID, Is.EqualTo("VgBalloonGloveInflated"));

            entMan.DeleteEntity(human);
            entMan.DeleteEntity(blown.Value);
            entMan.DeleteEntity(fromTank.Value);
        });

        await pair.CleanReturnAsync();
    }
}
