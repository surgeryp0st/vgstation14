#nullable enable
using System.Linq;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 ready-made medicine: bottles, the inaprovaline pill bottle and the lethal injection syringe.</summary>
[TestFixture]
public sealed class VgMedicineTest
{
    [Test]
    [TestCase("VgBottleAntiToxin", "drink", "anti_toxin", 30)]
    [TestCase("VgBottleInaprovaline", "drink", "inaprovaline", 30)]
    [TestCase("VgPillInaprovaline", "food", "inaprovaline", 30)]
    [TestCase("VgGiantSyringeChloral", "injector", "ChloralHydrate", 50)]
    public async Task Contents(string proto, string solution, string reagent, int amount)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnEntity(proto, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, solution, out _, out var sol));
            Assert.That(sol!.GetTotalPrototypeQuantity(reagent).Int(), Is.EqualTo(amount));
            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PillBottleHoldsSevenPills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var uid = entMan.SpawnEntity("VgPillBottleInaprovaline", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var stored = entMan.GetComponent<StorageComponent>(uid).Container.ContainedEntities;
            Assert.That(stored.Count(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "VgPillInaprovaline"), Is.EqualTo(7));
            entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }
}
