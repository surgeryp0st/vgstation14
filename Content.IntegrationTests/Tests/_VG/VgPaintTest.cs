#nullable enable
using System.Linq;
using Content.Server._VG.Cleaning;
using Content.Server._VG.Painting;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Painting;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 paint: paint keeps one colour per container and blends what's poured in, buckets are named after it,
///     a brush or roller dips in it and paints floors and walls, wet paint gets on feet, acetone takes it off.
/// </summary>
[TestFixture]
[TestOf(typeof(VgPaintSystem))]
public sealed class VgPaintTest
{
    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static async Task<EntityUid> Floor(Content.IntegrationTests.Pair.TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = server.EntMan.System<SharedMapSystem>();
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 6; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            var gravity = server.EntMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;
        });
        return map.Grid.Owner;
    }

    [Test]
    public async Task PaintMixes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var red = Color.FromHex("#FF0000");
            var yellow = Color.FromHex("#FFFF00");

            // One entry of acrylic, its colour blended in vg13's RYB space (BlendRYB: half red, half yellow is a
            // light orange).
            var solution = new Solution();
            solution.AddReagent(VgPaint.With(VgPaint.Acrylic, red), 10);
            solution.AddReagent(VgPaint.With(VgPaint.Acrylic, yellow), 10);
            Assert.That(solution.Contents, Has.Count.EqualTo(1));
            Assert.That(solution.Volume, Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(VgPaint.ColorOf(solution.Contents[0].Reagent)!.Value.ToHexNoAlpha(), Is.EqualTo("#FFBF80"));

            // Paint added without a colour is white acrylic.
            var plain = new Solution(VgPaint.Acrylic, 5);
            Assert.That(VgPaint.ColorOf(plain.Contents[0].Reagent), Is.EqualTo(Color.White));

            // Nano paint absorbs the acrylic it's mixed with.
            var nano = new Solution();
            nano.AddReagent(VgPaint.With(VgPaint.NanoPaint, Color.FromHex("#0000FF")), 10);
            nano.AddReagent(VgPaint.With(VgPaint.Acrylic, red), 10);
            VgPaint.SpecialBehaviours(nano);
            Assert.That(nano.Contents.Select(r => r.Reagent.Prototype.Id), Is.EquivalentTo(new[] { VgPaint.NanoPaint }));
            Assert.That(nano.Volume, Is.EqualTo(FixedPoint2.New(20)));

            // Water and cleaners count toward cleaning a brush; paint doesn't.
            Assert.That(VgPaint.CleaningPercent(new Solution("Water", 10)), Is.EqualTo(1f));
            Assert.That(VgPaint.CleaningPercent(solution), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BucketsBrushesAndRollers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var paint = entMan.System<VgPaintSystem>();
            var floor = entMan.System<VgFloorSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            // A filled bucket is named after its colour (vg13's colors_all).
            var bucket = entMan.SpawnEntity("VgPaintBucketRed", At(grid, 1, 1));
            Assert.That(entMan.GetComponent<MetaDataComponent>(bucket).EntityName, Is.EqualTo("paint bucket (Red)"));
            Assert.That(solutions.TryGetSolution(bucket, VgPaintSystem.BucketSolution, out _, out var bucketSolution));
            Assert.That(bucketSolution!.Volume, Is.EqualTo(FixedPoint2.New(150)));

            var user = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            var roller = entMan.SpawnEntity("VgPaintRoller", At(grid, 1, 1));
            Assert.That(hands.TryPickupAnyHand(user, roller));

            // Dipping it in the bucket.
            interaction.InteractUsing(user, roller, bucket, At(grid, 1, 1));
            var tool = entMan.GetComponent<VgPaintToolComponent>(roller);
            Assert.That(tool.Color?.ToHexNoAlpha(), Is.EqualTo("#D52127"), "dipped in the red");

            // Three strokes of the roller on a tile: the border, more of it, then the whole tile.
            Assert.That(floor.TryFloor(At(grid, 2, 1), out var tile));
            paint.StrokeFloor(tile!.Value, tool.Color!.Value, Direction.West, tool.Stroke);
            var coat = paint.FloorPaint(tile.Value, false);
            Assert.That(coat, Is.Not.Null);
            Assert.That(coat!.Value.Comp.Layers[^1].Mask, Is.EqualTo("border_roller"));
            paint.StrokeFloor(tile.Value, tool.Color!.Value, Direction.West, tool.Stroke);
            Assert.That(coat.Value.Comp.Layers[^1].Mask, Is.EqualTo("border_roller_progress"));
            paint.StrokeFloor(tile.Value, tool.Color!.Value, Direction.West, tool.Stroke);
            Assert.That(coat.Value.Comp.Layers, Has.Count.EqualTo(1), "a full coat covers the strokes");
            Assert.That(coat.Value.Comp.Layers[0].Mask, Is.Null);

            // A wall takes two strokes of the side, then is covered.
            var wall = entMan.SpawnEntity("WallSolid", At(grid, 5, 5));
            Assert.That(paint.IsWall(wall));
            var wallPaint = paint.WallPaint(wall);
            paint.AddStroke(wallPaint, tool.Color!.Value, Direction.South, "wall_side", null, false);
            paint.AddStroke(wallPaint, tool.Color!.Value, Direction.South, "wall_side", null, false);
            Assert.That(entMan.GetComponent<VgPaintedComponent>(wall).Layers.Single().Mask, Is.Null);

            // Water cleans the roller.
            var beaker = entMan.SpawnEntity("Beaker", At(grid, 1, 1));
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var beakerSoln, out _));
            solutions.TryAddReagent(beakerSoln!.Value, "Water", 20, out _);
            interaction.InteractUsing(user, roller, beaker, At(grid, 1, 1));
            Assert.That(tool.Color, Is.Null, "washed out");

            // Stepping on wet paint: paint on the shoes.
            var walker = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            var inventory = entMan.System<InventorySystem>();
            inventory.TryUnequip(walker, "shoes", out _, force: true);
            Assert.That(inventory.SpawnItemInSlot(walker, "shoes", "ClothingShoesBootsJack", true, true));
            Assert.That(entMan.System<VgTileMovementSystem>().Step(walker, Direction.East, TimeSpan.Zero));
            Assert.That(inventory.TryGetSlotEntity(walker, "shoes", out var boots));
            Assert.That(entMan.TryGetComponent<VgTrackBloodComponent>(boots, out var track), "wet paint on the boots");
            Assert.That(track!.Dna, Does.Contain(VgPaintSystem.WetPaint));
            Assert.That(entMan.GetComponent<VgBloodStainedComponent>(boots!.Value).Paint, "they look painted");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SplashedPaintAndAcetone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var paint = entMan.System<VgPaintSystem>();
            var floor = entMan.System<VgFloorSystem>();
            var puddles = entMan.System<PuddleSystem>();
            var blue = Color.FromHex("#0000FF");

            // Paint splashed on the floor coats it.
            var splash = new Solution();
            splash.AddReagent(VgPaint.With(VgPaint.Acrylic, blue), 10);
            puddles.TrySpillAt(At(grid, 3, 3), splash, out _);
            Assert.That(floor.TryFloor(At(grid, 3, 3), out var tile));
            var coat = paint.FloorPaint(tile!.Value, false);
            Assert.That(coat, Is.Not.Null, "the floor is painted");
            Assert.That(coat!.Value.Comp.Layers.Single().Color.ToHexNoAlpha(), Is.EqualTo("#0000FF"));

            // Nano paint glows.
            puddles.TrySpillAt(At(grid, 4, 3), new Solution(VgPaint.NanoPaint, 10), out _);
            Assert.That(floor.TryFloor(At(grid, 4, 3), out var nanoTile));
            var nano = paint.FloorPaint(nanoTile!.Value, false);
            Assert.That(nano!.Value.Comp.Nano);
            Assert.That(entMan.System<Robust.Shared.GameObjects.SharedPointLightSystem>().TryGetLight(nano.Value, out var glow) && glow.Enabled);

            // Acetone takes it off.
            puddles.TrySpillAt(At(grid, 3, 3), new Solution(VgPaint.Acetone, 10), out _);
            Assert.That(entMan.Deleted(coat.Value) || entMan.IsQueuedForDeletion(coat.Value), "acetone strips the paint");

            // Painted people: acetone cleans the paint off them.
            var human = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            var inventory = entMan.System<InventorySystem>();
            Assert.That(inventory.SpawnItemInSlot(human, "jumpsuit", "ClothingUniformJumpsuitColorGrey", true, true));
            paint.PaintPerson(human, blue, null);
            Assert.That(inventory.TryGetSlotEntity(human, "jumpsuit", out var uniform));
            Assert.That(entMan.TryGetComponent<VgBloodStainedComponent>(uniform, out var stain) && stain.Paint, "paint on the clothes");
            entMan.System<Content.Shared.Chemistry.ReactiveSystem>()
                .DoEntityReaction(human, new Solution(VgPaint.Acetone, 10), Content.Shared.Chemistry.ReactionMethod.Touch);
            Assert.That(entMan.HasComponent<VgBloodStainedComponent>(uniform), Is.False, "acetone cleans it off");
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    ///     With the player's "strokes face where you click" option, a corner stroke goes in the clicked quarter and an
    ///     edge stroke on the nearest edge.
    /// </summary>
    [Test]
    public async Task StrokesFaceTheClick()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await pair.Client.WaitPost(() => pair.Client.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.PaintStrokeByClick, true));
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var paint = entMan.System<VgPaintSystem>();
            var floor = entMan.System<VgFloorSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            var roller = entMan.SpawnEntity("VgPaintRoller", At(grid, 1, 1));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, roller));
            var tool = entMan.GetComponent<VgPaintToolComponent>(roller);
            tool.Color = Color.FromHex("#FF0000");

            // The top left of the tile east of the painter: a corner stroke facing west (vg13's top left corner).
            tool.Stroke = "border_corner";
            interaction.InteractDoAfter(user, roller, null, new EntityCoordinates(grid, 2.2f, 1.8f), canReach: true);
            Assert.That(floor.TryFloor(At(grid, 2, 1), out var tile));
            var coat = paint.FloorPaint(tile!.Value, false);
            Assert.That(coat!.Value.Comp.Layers[^1].Dir, Is.EqualTo(Direction.West));

            // Near the top edge of another tile: an edge stroke facing north.
            tool.Stroke = "border_half";
            interaction.InteractDoAfter(user, roller, null, new EntityCoordinates(grid, 1.5f, 2.9f), canReach: true);
            Assert.That(floor.TryFloor(At(grid, 1, 2), out var above));
            Assert.That(paint.FloorPaint(above!.Value, false)!.Value.Comp.Layers[^1].Dir, Is.EqualTo(Direction.North));
        });

        await pair.CleanReturnAsync();
    }
}
