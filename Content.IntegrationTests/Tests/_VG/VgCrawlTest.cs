#nullable enable
using Content.Shared._VG.Movement;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids.Components;
using Content.Shared.Slippery;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 lying down and slipping: crawling by clicking the floor next to you, tables holding crawlers back, and the
///     slides after a slip being tile steps.
/// </summary>
[TestFixture]
[TestOf(typeof(VgTileMovementSystem))]
public sealed class VgCrawlTest
{
    /// <summary>
    ///     A floor of 10 x 3 tiles with air and gravity.
    /// </summary>
    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, Entity<MapGridComponent> Grid)> Floor()
    {
        var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 10; x++)
            {
                for (var y = 0; y < 3; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;

            var air = new Content.Shared.Atmos.GasMixture(Content.Shared.Atmos.Atmospherics.CellVolume) { Temperature = Content.Shared.Atmos.Atmospherics.T20C };
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, 82.10312f);
            entMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        return (pair, map.Grid);
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static Vector2i TileOf(IEntityManager entMan, Entity<MapGridComponent> grid, EntityUid uid)
    {
        return entMan.System<SharedMapSystem>().LocalToTile(grid, grid.Comp, entMan.GetComponent<TransformComponent>(uid).Coordinates);
    }

    [Test]
    public async Task LyingHumansCrawlByClickingAndTablesHoldThemBack()
    {
        var (pair, grid) = await Floor();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var tile = entMan.System<VgTileMovementSystem>();

        EntityUid human = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            entMan.SpawnEntity("Table", At(grid, 3, 1));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(tile.TryCrawl(human, At(grid, 2, 1)), Is.False, "standing up, a click isn't a crawl");
            Assert.That(entMan.System<StandingStateSystem>().Down(human));
            Assert.That(tile.LyingDown(human), "on the floor, a mob doesn't walk");
            Assert.That(tile.TryCrawl(human, At(grid, 4, 1)), Is.False, "only the tiles next to you");
            Assert.That(tile.TryCrawl(human, At(grid, 2, 1)), "a click on the floor next to you crawls");
            Assert.That(TileOf(entMan, grid, human), Is.EqualTo(new Vector2i(2, 1)));
            Assert.That(tile.TryCrawl(human, At(grid, 3, 1)), Is.False, "not again until the crawl is done (2 deciseconds)");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(10 / 30f));
        await server.WaitAssertion(() =>
        {
            Assert.That(tile.TryCrawl(human, At(grid, 3, 1)), "a crawl onto the table's tile is tried");
            Assert.That(TileOf(entMan, grid, human), Is.EqualTo(new Vector2i(2, 1)), "but the table holds a crawler back");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid Puddle(IEntityManager entMan, EntityCoordinates at, string reagent)
    {
        var puddle = entMan.SpawnEntity("Puddle", at);
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var comp = entMan.GetComponent<PuddleComponent>(puddle);
        Assert.That(solutions.TryGetSolution(puddle, comp.SolutionName, out var soln));
        solutions.TryAddSolution(soln!.Value, new Solution(reagent, 20));
        return puddle;
    }

    [Test]
    public async Task SlipsSlideTileByTile()
    {
        var (pair, grid) = await Floor();
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid wet = default, lubed = default;
        await server.WaitPost(() =>
        {
            wet = entMan.SpawnEntity("MobHuman", At(grid, 1, 0));
            lubed = entMan.SpawnEntity("MobHuman", At(grid, 1, 2));
            var xforms = entMan.System<SharedTransformSystem>();
            xforms.SetLocalRotation(wet, Direction.East.ToAngle());
            xforms.SetLocalRotation(lubed, Direction.East.ToAngle());

            var water = Puddle(entMan, At(grid, 1, 0), "Water");
            var lube = Puddle(entMan, At(grid, 1, 2), "SpaceLube");
            var slippery = entMan.System<SlipperySystem>();
            slippery.TrySlip(water, entMan.GetComponent<SlipperyComponent>(water), wet);
            slippery.TrySlip(lube, entMan.GetComponent<SlipperyComponent>(lube), lubed);
        });

        // Lube's four more steps, a decisecond apart.
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(TileOf(entMan, grid, wet), Is.EqualTo(new Vector2i(2, 0)), "water: a step on");
            Assert.That(TileOf(entMan, grid, lubed), Is.EqualTo(new Vector2i(6, 2)), "lube: a step, then four more");
        });

        await pair.CleanReturnAsync();
    }
}
