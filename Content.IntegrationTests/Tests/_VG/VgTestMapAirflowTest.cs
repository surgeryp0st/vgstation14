#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Atmos;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     The VgTest map's air is settled: nothing on it gets thrown by airflow while it idles (airflow isn't predicted, so
///     it would rubber-band players).
/// </summary>
[TestFixture]
public sealed class VgTestMapAirflowTest
{
    [Test]
    public async Task NoAirflowOnTheTestMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        EntityUid grid = default;

        await server.WaitPost(() =>
        {
            entMan.System<SharedMapSystem>().CreateMap(out _);
            Assert.That(entMan.System<MapLoaderSystem>().TryLoadMap(
                new Robust.Shared.Utility.ResPath("Maps/_VG/vg_test.yml"), out _, out var grids));
            grid = grids!.First().Owner;
            entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, -4.5f, 2.5f));
        });

        var thrown = new HashSet<string>();
        for (var i = 0; i < 10; i++)
        {
            await pair.RunTicksSync(30);
            await server.WaitPost(() =>
            {
                var query = entMan.EntityQueryEnumerator<VgAirflowComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var airflow, out var xform))
                {
                    thrown.Add($"{entMan.ToPrettyString(uid)} at {xform.LocalPosition} (max {airflow.MaxDifferential:0} kPa)");
                }
            });
        }

        Assert.That(thrown, Is.Empty, "airflow on the test map:\n" + string.Join("\n", thrown));
        await pair.CleanReturnAsync();
    }
}
