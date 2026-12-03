#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Construction;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 easel (easel.dm): a wrench takes it apart into three wooden planks.</summary>
[TestFixture]
public sealed class VgEaselTest
{
    [Test]
    public async Task WrenchDismantlesIntoPlanks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgWrenchDismantleSystem>();

        EntityUid easel = default;
        List<EntityUid> planks = new();
        await server.WaitPost(() =>
        {
            easel = entMan.SpawnEntity("VgEasel", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            planks = sys.Dismantle((easel, entMan.GetComponent<VgWrenchDismantleComponent>(easel)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(easel), Is.True);
            Assert.That(planks.Sum(p => entMan.GetComponent<StackComponent>(p).Count), Is.EqualTo(3));
            Assert.That(planks.All(p => entMan.GetComponent<StackComponent>(p).StackTypeId == "WoodPlank"), Is.True);
            foreach (var plank in planks)
            {
                entMan.DeleteEntity(plank);
            }
        });

        await pair.CleanReturnAsync();
    }
}
