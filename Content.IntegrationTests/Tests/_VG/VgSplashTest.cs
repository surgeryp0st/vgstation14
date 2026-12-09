#nullable enable
using System.Linq;
using Content.Server._VG.Chemistry;
using Content.Shared._VG.Painting;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared._VG.Cleaning;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 glass containers clicked on the floor splash it: everything in a bucket, a paint bucket's transfer amount.
/// </summary>
[TestFixture]
[TestOf(typeof(VgSplashSystem))]
public sealed class VgSplashTest
{
    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    [Test]
    public async Task ContainersSplashTheFloor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 4; x++)
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, 1), plating);

            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));

            // A bucket of water: all of it on the floor.
            var bucket = entMan.SpawnEntity("VgBucket", At(grid, 1, 1));
            Assert.That(solutions.TryGetDrainableSolution(bucket, out var soln, out _));
            solutions.TryAddReagent(soln!.Value, "Water", 50, out _);
            Assert.That(hands.TryPickupAnyHand(user, bucket));
            Assert.That(interaction.InteractDoAfter(user, bucket, null, At(grid, 2, 1), canReach: true), "handled");
            Assert.That(soln.Value.Comp.Solution.Volume.Float(), Is.Zero);
            Assert.That(entMan.EntityQuery<VgWetFloorComponent>().Any(), "the floor is wet");

            // An empty one splashes nothing.
            Assert.That(interaction.InteractDoAfter(user, bucket, null, At(grid, 2, 1), canReach: true), "handled when empty");

            // A paint bucket splashes its transfer amount (vg13 controlled_splash).
            Assert.That(hands.TryDrop(user, bucket));
            var paint = entMan.SpawnEntity("VgPaintBucketRed", At(grid, 1, 1));
            Assert.That(solutions.TryGetDrainableSolution(paint, out var paintSoln, out var paintSolution));
            var before = paintSolution!.Volume;
            var amount = entMan.GetComponent<SolutionTransferComponent>(paint).TransferAmount;
            Assert.That(hands.TryPickupAnyHand(user, paint));
            interaction.InteractDoAfter(user, paint, null, At(grid, 3, 1), canReach: true);
            Assert.That(paintSoln!.Value.Comp.Solution.Volume, Is.EqualTo(before - amount));
            Assert.That(entMan.EntityQuery<VgPaintedComponent>().Any(), "the floor is painted");
        });

        await pair.CleanReturnAsync();
    }
}
