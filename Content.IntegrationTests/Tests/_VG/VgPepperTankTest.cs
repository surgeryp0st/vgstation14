#nullable enable
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 pepper spray refiller (reagent_dispenser.dm): 1000 units of condensed capsaicin, 45 at a time.</summary>
[TestFixture]
public sealed class VgPepperTankTest
{
    [Test]
    public async Task HoldsCondensedCapsaicin()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var tank = entMan.SpawnEntity("VgPepperTank", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(tank, "tank", out _, out var solution));
            Assert.That(solution!.GetTotalPrototypeQuantity("condensedcapsaicin").Float(), Is.EqualTo(1000f));
            Assert.That(entMan.GetComponent<ReagentTankComponent>(tank).TransferAmount.Float(), Is.EqualTo(45f));
        });

        await pair.CleanReturnAsync();
    }
}
