#nullable enable
using System.Linq;
using Content.Server._VG.Cleaning;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's janitorial gear: the mop bucket and the janicart, and SS14's janitor items standing in for vg13's.
/// </summary>
[TestFixture]
public sealed class VgJanitorTest
{
    private static async Task<EntityUid> Floor(Content.IntegrationTests.Pair.TestPair pair)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = server.EntMan.System<SharedMapSystem>();
            for (var x = -3; x < 7; x++)
            {
                for (var y = -3; y < 8; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
            }
        });
        return map.Grid.Owner;
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static float Volume(IEntityManager entMan, EntityUid uid, string solution)
    {
        Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, solution, out _, out var soln));
        return soln!.Volume.Float();
    }

    [Test]
    public async Task MopBucketWetsTheMop()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var janitor = entMan.System<VgJanitorSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            var bucket = entMan.SpawnEntity("VgMopBucketFull", At(grid, 1, 0));
            var mop = entMan.SpawnEntity("MopItem", At(grid, 0, 0));
            var absorbent = entMan.GetComponent<AbsorbentComponent>(mop);
            var refill = entMan.GetComponent<VgMopRefillComponent>(bucket);

            // vg13 mop_act(): topped up to 25 units.
            janitor.WetMop(user, (mop, absorbent), (bucket, refill));
            Assert.That(Volume(entMan, mop, absorbent.SolutionName), Is.EqualTo(25).Within(0.01f));
            Assert.That(Volume(entMan, bucket, "tank"), Is.EqualTo(75).Within(0.01f));

            // A mop holding 25 takes no more.
            janitor.WetMop(user, (mop, absorbent), (bucket, refill));
            Assert.That(Volume(entMan, bucket, "tank"), Is.EqualTo(75).Within(0.01f));

            // vg13 attack_hand(): the wheels lock and unlock.
            var wheels = entMan.GetComponent<VgWheelLockComponent>(bucket);
            janitor.ToggleWheels((bucket, wheels), user);
            Assert.That(entMan.GetComponent<TransformComponent>(bucket).Anchored);
            janitor.ToggleWheels((bucket, wheels), user);
            Assert.That(entMan.GetComponent<TransformComponent>(bucket).Anchored, Is.False);

            // SS14's mop bucket is vg13's.
            var ss14 = entMan.SpawnEntity("MopBucket", At(grid, 2, 0));
            Assert.That(entMan.HasComponent<VgMopRefillComponent>(ss14));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JanicartCarriesWaterAndCleans()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        EntityUid cart = default;
        EntityUid shoe = default;
        await server.WaitAssertion(() =>
        {
            var janitor = entMan.System<VgJanitorSystem>();
            var floor = entMan.System<VgFloorSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            cart = entMan.SpawnEntity("VehicleJanicart", At(grid, 0, 2));
            Assert.That(entMan.HasComponent<VgJanicartComponent>(cart), "SS14's janicart is vg13's");

            // vg13 set_keys(): its key on its tile.
            var key = entMan.System<EntityLookupSystem>().GetEntitiesInRange(At(grid, 0, 2), 0.4f)
                .FirstOrDefault(e => entMan.System<TagSystem>().HasTag(e, "JanicartKeys"));
            Assert.That(key, Is.Not.EqualTo(EntityUid.Invalid), "the key comes with it");

            // vg13 mop_act(): three units a time.
            Assert.That(solutions.TryGetSolution(cart, "tank", out var tank, out _));
            solutions.TryAddSolution(tank!.Value, new Solution("Water", 10));
            var mop = entMan.SpawnEntity("MopItem", At(grid, 0, 0));
            var absorbent = entMan.GetComponent<AbsorbentComponent>(mop);
            janitor.WetMop(user, (mop, absorbent), (cart, entMan.GetComponent<VgMopRefillComponent>(cart)));
            Assert.That(Volume(entMan, mop, absorbent.SolutionName), Is.EqualTo(3).Within(0.01f));
            Assert.That(Volume(entMan, cart, "tank"), Is.EqualTo(7).Within(0.01f));

            // Upgraded, it cleans the tile it drives onto.
            var comp = entMan.GetComponent<VgJanicartComponent>(cart);
            janitor.Upgrade((cart, comp));
            Assert.That(entMan.GetComponent<MetaDataComponent>(cart).EntityName, Is.EqualTo("upgraded janicart"));
            floor.MakeMess("VgBlood", Tile(entMan, grid, 1, 2));
            shoe = entMan.SpawnEntity("ClothingShoesColorBlack", At(grid, 1, 2));
            entMan.EnsureComponent<VgBloodStainedComponent>(shoe);
            entMan.System<SharedTransformSystem>().SetCoordinates(cart, At(grid, 1, 2));
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var floor = entMan.System<VgFloorSystem>();
            Assert.That(floor.FindMess(Tile(entMan, grid, 1, 2), "VgBlood"), Is.Null, "the blood is cleaned up");
            Assert.That(entMan.HasComponent<VgBloodStainedComponent>(shoe), Is.False, "and the shoe");

            // Switched to clean nothing, it doesn't.
            var janitor = entMan.System<VgJanitorSystem>();
            var comp = entMan.GetComponent<VgJanicartComponent>(cart);
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            janitor.ToggleCleanMode((cart, comp), user);
            Assert.That(comp.CleanMode, Is.EqualTo(VgJanicleanMode.None));
            floor.MakeMess("VgBlood", Tile(entMan, grid, 2, 2));
            entMan.System<SharedTransformSystem>().SetCoordinates(cart, At(grid, 2, 2));
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgFloorSystem>().FindMess(Tile(entMan, grid, 2, 2), "VgBlood"), Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JanicartTakesATrashBag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var janitor = entMan.System<VgJanitorSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            var cart = entMan.SpawnEntity("VgJanicart", At(grid, 1, 0));
            var bag = entMan.SpawnEntity("TrashBag", At(grid, 0, 0));
            var container = entMan.System<SharedContainerSystem>();
            Assert.That(container.Insert(bag, container.EnsureContainer<ContainerSlot>(cart, VgJanicartComponent.BagContainer)));
            Assert.That(janitor.Bag(cart), Is.EqualTo(bag));

            janitor.RemoveBag((cart, entMan.GetComponent<VgJanicartComponent>(cart)), user);
            Assert.That(janitor.Bag(cart), Is.Null);
            Assert.That(entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().IsHolding(user, bag), "the bag is in hand");

            // vg13's wet floor sign: an item, not something to wear.
            var sign = entMan.SpawnEntity("WetFloorSign", At(grid, 0, 0));
            Assert.That(entMan.HasComponent<Content.Shared.Clothing.Components.ClothingComponent>(sign), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    private static TileRef Tile(IEntityManager entMan, EntityUid grid, int x, int y)
    {
        Assert.That(entMan.System<VgFloorSystem>().TryFloor(At(grid, x, y), out var tile));
        return tile!.Value;
    }
}
