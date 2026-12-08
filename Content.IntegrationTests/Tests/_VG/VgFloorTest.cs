#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Cleaning;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Disease;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Slip;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's floors: no puddles, wet floors that dry, blood and vomit on the floor, bloody feet and footprints, mops.
/// </summary>
[TestFixture]
public sealed class VgFloorTest
{
    /// <summary>
    ///     A test map with plating from (-3, -3) to (6, 7) and gravity.
    /// </summary>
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

            var gravity = server.EntMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;
        });
        return map.Grid.Owner;
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static TileRef Tile(IEntityManager entMan, EntityUid grid, int x, int y)
    {
        Assert.That(entMan.System<VgFloorSystem>().TryFloor(At(grid, x, y), out var tile));
        return tile!.Value;
    }

    private static List<EntityUid> OnTile(IEntityManager entMan, EntityUid grid, int x, int y)
    {
        return entMan.System<VgFloorSystem>().OnTile(Tile(entMan, grid, x, y)).ToList();
    }

    private static EntityUid? Find(IEntityManager entMan, EntityUid grid, int x, int y, string proto)
    {
        return entMan.System<VgFloorSystem>().FindMess(Tile(entMan, grid, x, y), proto);
    }

    [Test]
    public async Task SpillsLeaveNoPuddles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var puddles = entMan.System<PuddleSystem>();

            // Water: 3 units wet the floor (vg13 water reaction_turf()), and that's all.
            Assert.That(puddles.TrySpillAt(At(grid, 0, 0), new Solution("Water", 10), out _), Is.False, "water leaves no mess");
            Assert.That(entMan.EntityQuery<PuddleComponent>().Any(), Is.False, "no puddles");
            var wet = entMan.System<VgFloorSystem>().FindWet(Tile(entMan, grid, 0, 0));
            Assert.That(wet, Is.Not.Null, "the floor is wet");
            Assert.That(entMan.GetComponent<VgSlipComponent>(wet!.Value).Kind, Is.EqualTo(VgSlipKind.Water));

            puddles.TrySpillAt(At(grid, 1, 0), new Solution("Water", 2), out _);
            Assert.That(entMan.System<VgFloorSystem>().FindWet(Tile(entMan, grid, 1, 0)), Is.Null, "2 units isn't enough");

            // Lube on the wet floor: lubed (wetter); water after it doesn't make it less so.
            puddles.TrySpillAt(At(grid, 0, 0), new Solution("SpaceLube", 1), out _);
            Assert.That(entMan.GetComponent<VgSlipComponent>(wet.Value).Kind, Is.EqualTo(VgSlipKind.Lube));
            puddles.TrySpillAt(At(grid, 0, 0), new Solution("Water", 10), out _);
            Assert.That(entMan.GetComponent<VgSlipComponent>(wet.Value).Kind, Is.EqualTo(VgSlipKind.Lube));
            Assert.That(OnTile(entMan, grid, 0, 0).Count(entMan.HasComponent<VgWetFloorComponent>), Is.EqualTo(1));

            // Vomit: a mess, handed back as the spill's "puddle".
            Assert.That(puddles.TrySpillAt(At(grid, 2, 0), new Solution("Vomit", 5), out var vomit));
            Assert.That(entMan.GetComponent<MetaDataComponent>(vomit).EntityPrototype!.ID, Is.EqualTo("VgVomit"));

            // Blood: a splatter in its colour with its DNA.
            var blood = new Solution();
            blood.AddReagent(new ReagentId("Blood", new List<ReagentData> { new DnaData { DNA = "AAAA" } }), 5);
            Assert.That(puddles.TrySpillAt(At(grid, 3, 0), blood, out var splatter));
            Assert.That(entMan.GetComponent<MetaDataComponent>(splatter).EntityPrototype!.ID, Is.EqualTo("VgBloodSplatter"));
            Assert.That(entMan.GetComponent<VgCleanableComponent>(splatter).Dna, Does.Contain("AAAA"));
            Assert.That(entMan.GetComponent<ForensicsComponent>(splatter).DNAs, Does.Contain("AAAA"));
            Assert.That(entMan.GetComponent<VgCleanableComponent>(splatter).Amount, Is.EqualTo(2));

            // Space cleaner cleans it away.
            puddles.TrySpillAt(At(grid, 3, 0), new Solution("SpaceCleaner", 5), out _);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(entMan, grid, 3, 0, "VgBloodSplatter"), Is.Null, "space cleaner cleans the blood");

            // vg13 wet(800): dry after 80 seconds.
            var wet = entMan.System<VgFloorSystem>().FindWet(Tile(entMan, grid, 0, 0))!.Value;
            entMan.GetComponent<VgWetFloorComponent>(wet).DriesAt = server.ResolveDependency<IGameTiming>().CurTime;
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgFloorSystem>().FindWet(Tile(entMan, grid, 0, 0)), Is.Null, "it dried");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BloodyFeetLeaveFootprints()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        EntityUid human = default;
        EntityUid barefoot = default;
        await server.WaitAssertion(() =>
        {
            var floor = entMan.System<VgFloorSystem>();
            var tiles = entMan.System<VgTileMovementSystem>();
            var inventory = entMan.System<InventorySystem>();

            human = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            inventory.TryUnequip(human, "shoes", out _, force: true);
            Assert.That(inventory.SpawnItemInSlot(human, "shoes", "ClothingShoesBootsJack", true, true));
            var boots = inventory.TryGetSlotEntity(human, "shoes", out var shoes) ? shoes!.Value : default;

            // Blood on the next tile (vg13 blood: amount 5).
            var blood = floor.MakeMess("VgBlood", Tile(entMan, grid, 1, 0), Color.FromHex("#A10808"), ["BBBB"]);
            Assert.That(entMan.GetComponent<VgCleanableComponent>(blood).Amount, Is.EqualTo(5));

            // Stepping into it: no prints yet (feet were clean), and the boots are bloody.
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.Zero));
            Assert.That(entMan.TryGetComponent<VgTrackBloodComponent>(boots, out var track), "blood on the boots");
            Assert.That(track!.Steps, Is.EqualTo(5));
            Assert.That(track.Dna, Does.Contain("BBBB"));
            Assert.That(entMan.HasComponent<VgBloodStainedComponent>(boots), "they look bloody");
            Assert.That(entMan.GetComponent<VgCleanableComponent>(blood).Amount, Is.EqualTo(4), "the blood is a step thinner");
            Assert.That(Find(entMan, grid, 1, 0, "VgFootprintsBoots"), Is.Null);

            // The next step: boot prints coming onto the new tile and going out of the bloody one.
            Assert.That(tiles.Step(human, Direction.East, TimeSpan.Zero));
            Assert.That(track.Steps, Is.EqualTo(4));
            var coming = Find(entMan, grid, 2, 0, "VgFootprintsBoots");
            var going = Find(entMan, grid, 1, 0, "VgFootprintsBoots");
            Assert.That(coming, Is.Not.Null, "jackboots leave boot prints");
            Assert.That(going, Is.Not.Null);
            var comingTracks = entMan.GetComponent<VgTracksComponent>(coming!.Value).Tracks;
            var goingTracks = entMan.GetComponent<VgTracksComponent>(going!.Value).Tracks;
            Assert.That(comingTracks[VgTracksComponent.Index(Direction.East, false)].A, Is.GreaterThan(0), "coming in eastward");
            Assert.That(goingTracks[VgTracksComponent.Index(Direction.East, true)].A, Is.GreaterThan(0), "going out eastward");
            Assert.That(comingTracks.Count(c => c.A > 0), Is.EqualTo(1));
            Assert.That(entMan.GetComponent<VgCleanableComponent>(coming.Value).Dna, Does.Contain("BBBB"));

            // Four more steps of prints, then the boots run dry.
            for (var i = 0; i < 5; i++)
            {
                Assert.That(tiles.Step(human, Direction.North, TimeSpan.Zero));
            }

            Assert.That(track.Steps, Is.Zero);
            Assert.That(Find(entMan, grid, 2, 4, "VgFootprintsBoots"), Is.Not.Null, "the fourth print");
            Assert.That(Find(entMan, grid, 2, 5, "VgFootprintsBoots"), Is.Null, "no fifth");

            // Barefoot, a human leaves human prints, on the mob's own feet.
            barefoot = entMan.SpawnEntity("MobHuman", At(grid, 0, 2));
            inventory.TryUnequip(barefoot, "shoes", out _, force: true);
            floor.AddBloodToFeet(barefoot, 3, Color.Red, ["CCCC"]);
            Assert.That(entMan.HasComponent<VgTrackBloodComponent>(barefoot));
            Assert.That(tiles.Step(barefoot, Direction.West, TimeSpan.Zero));
            Assert.That(Find(entMan, grid, -1, 2, "VgFootprints"), Is.Not.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MopsCleanAndWet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var floor = entMan.System<VgFloorSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            var mop = entMan.SpawnEntity("MopItem", At(grid, 0, 0));
            var absorbent = entMan.GetComponent<AbsorbentComponent>(mop);

            floor.MakeMess("VgBlood", Tile(entMan, grid, 1, 0));
            floor.MakeMess("VgVomit", Tile(entMan, grid, 1, 0));

            // A dry mop does nothing.
            entMan.System<VgCleanableSystem>().Mop(user, (mop, absorbent), At(grid, 1, 0));
            Assert.That(Find(entMan, grid, 1, 0, "VgBlood"), Is.Not.Null, "a dry mop doesn't clean");

            Assert.That(solutions.TryGetSolution(mop, absorbent.SolutionName, out var soln));
            solutions.TryAddSolution(soln!.Value, new Solution("Water", 5));
            entMan.System<VgCleanableSystem>().Mop(user, (mop, absorbent), At(grid, 1, 0));
            Assert.That(soln.Value.Comp.Solution.Volume.Float(), Is.EqualTo(4).Within(0.01f), "one unit used");
            Assert.That(floor.FindWet(Tile(entMan, grid, 1, 0)), Is.Not.Null, "a wet mop wets the floor");
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(entMan, grid, 1, 0, "VgBlood"), Is.Null, "the blood is mopped up");
            Assert.That(Find(entMan, grid, 1, 0, "VgVomit"), Is.Null, "and the vomit");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BleedingDripsAndVomitDries()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var floor = entMan.System<VgFloorSystem>();

            // vg13 blood_splatter(): a drip, then a splatter soaks it up.
            var drip = floor.BloodSplatter(At(grid, 0, 0), Color.Red, ["DDDD"], large: false);
            Assert.That(drip, Is.Not.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(drip!.Value).EntityPrototype!.ID, Is.EqualTo("VgBloodDrip"));
            Assert.That(entMan.GetComponent<VgCleanableComponent>(drip.Value).Amount, Is.Zero, "drips are too little to track");
            var splatter = floor.BloodSplatter(At(grid, 0, 0), Color.Red, ["DDDD"], large: true);
            Assert.That(entMan.Deleted(drip.Value) || entMan.IsQueuedForDeletion(drip.Value), "the splatter soaks up the drip");
            Assert.That(entMan.GetComponent<MetaDataComponent>(splatter!.Value).EntityPrototype!.ID, Is.EqualTo("VgBloodSplatter"));

            // vg13 add_vomit_floor(active = 1): a pool holding what came up, until it dries.
            var vomit = floor.AddVomit(At(grid, 1, 0), new Solution("Vomit", 3));
            Assert.That(vomit, Is.Not.Null);
            var drying = entMan.GetComponent<VgDryingComponent>(vomit!.Value);
            floor.DryUp((vomit.Value, drying));
            Assert.That(entMan.GetComponent<MetaDataComponent>(vomit.Value).EntityName, Is.EqualTo("dry vomit"));
            Assert.That(entMan.GetComponent<VgCleanableComponent>(vomit.Value).Amount, Is.Zero);
            Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(vomit.Value, VgFloorSystem.DryingSolution, out _, out var left));
            Assert.That(left!.Volume.Float(), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReagentsLeaveTheirMesses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var puddles = entMan.System<PuddleSystem>();
            var floor = entMan.System<VgFloorSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            // Carbon: dirt.
            puddles.TrySpillAt(At(grid, 0, 0), new Solution("Carbon", 5), out _);
            Assert.That(Find(entMan, grid, 0, 0, "VgDirt"), Is.Not.Null, "carbon leaves dirt");

            // Salt and pepper: 10 units or more.
            puddles.TrySpillAt(At(grid, 1, 0), new Solution("TableSalt", 5), out _);
            Assert.That(Find(entMan, grid, 1, 0, "VgSalt"), Is.Null, "5 units of salt isn't enough");
            puddles.TrySpillAt(At(grid, 1, 0), new Solution("TableSalt", 10), out _);
            Assert.That(Find(entMan, grid, 1, 0, "VgSalt"), Is.Not.Null, "10 is");
            puddles.TrySpillAt(At(grid, 2, 0), new Solution("Blackpepper", 10), out _);
            Assert.That(Find(entMan, grid, 2, 0, "VgPepper"), Is.Not.Null);

            // Welding fuel: liquid fuel holding it.
            puddles.TrySpillAt(At(grid, 0, 4), new Solution("WeldingFuel", 2), out _);
            var fuel = Find(entMan, grid, 0, 4, "VgLiquidFuel");
            Assert.That(fuel, Is.Not.Null, "fuel on the floor");
            // vg13 Spread(): a quarter flows onto each open neighbour, so it's spread out but none is lost.
            var total = 0f;
            for (var x = -3; x < 7; x++)
            {
                for (var y = -3; y < 8; y++)
                {
                    if (Find(entMan, grid, x, y, "VgLiquidFuel") is { } f &&
                        solutions.TryGetSolution(f, VgFloorSystem.FuelSolution, out _, out var fuelSoln))
                        total += fuelSoln.GetTotalPrototypeQuantity("WeldingFuel").Float();
                }
            }

            Assert.That(total, Is.EqualTo(2).Within(0.01f));

            // Sodium polyacrylate dries a wet floor and leaves gel.
            puddles.TrySpillAt(At(grid, 3, 0), new Solution("Water", 5), out _);
            Assert.That(floor.FindWet(Tile(entMan, grid, 3, 0)), Is.Not.Null);
            puddles.TrySpillAt(At(grid, 3, 0), new Solution("SodiumPolyacrylate", 5), out _);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<VgFloorSystem>().FindWet(Tile(entMan, grid, 3, 0)), Is.Null, "polyacrylate dries the floor");
            Assert.That(Find(entMan, grid, 3, 0, "VgPolyacrylateGel"), Is.Not.Null, "and leaves gel");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GlueSlowsAndWaterRemovesIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        EntityUid human = default;
        await server.WaitAssertion(() =>
        {
            var puddles = entMan.System<PuddleSystem>();
            human = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            var movement = entMan.System<VgMovementSystem>();
            Assert.That(movement.TileSlowdown(human), Is.EqualTo(1));

            puddles.TrySpillAt(At(grid, 0, 0), new Solution("SpaceGlue", 5), out _);
            Assert.That(Find(entMan, grid, 0, 0, "VgGlue"), Is.Not.Null, "glue on the floor");
            Assert.That(movement.TileSlowdown(human), Is.EqualTo(4), "glue slows four times");

            puddles.TrySpillAt(At(grid, 0, 0), new Solution("Water", 5), out _);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(entMan, grid, 0, 0, "VgGlue"), Is.Null, "water washes the glue away");
            Assert.That(entMan.System<VgMovementSystem>().TileSlowdown(human), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LuminolShowsOldBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var puddles = entMan.System<PuddleSystem>();
            puddles.TrySpillAt(At(grid, 0, 0), new Solution("Blood", 5), out _);
            puddles.TrySpillAt(At(grid, 0, 0), new Solution("SpaceCleaner", 5), out _);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var puddles = entMan.System<PuddleSystem>();
            Assert.That(Find(entMan, grid, 0, 0, "VgBloodSplatter"), Is.Null, "cleaned");
            Assert.That(entMan.System<VgFloorSystem>().HadBlood(Tile(entMan, grid, 0, 0)), "but it had blood");

            puddles.TrySpillAt(At(grid, 0, 0), new Solution("luminol", 5), out _);
            puddles.TrySpillAt(At(grid, 1, 0), new Solution("luminol", 5), out _);
            Assert.That(Find(entMan, grid, 0, 0, "VgBlueGlow"), Is.Not.Null, "luminol shows where the blood was");
            Assert.That(Find(entMan, grid, 1, 0, "VgBlueGlow"), Is.Null, "and nowhere else");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BloodSpraysAndCarriesPathogens()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        EntityUid human = default;
        string key = string.Empty;
        await server.WaitAssertion(() =>
        {
            var floor = entMan.System<VgFloorSystem>();
            var disease = entMan.System<Content.Server._VG.Disease.VgDiseaseSystem>();

            // Spilled infected blood: the splatter carries its blood-borne strain.
            var strain = Content.Server._VG.Disease.VgDisease.OfForm(VgPathogenForm.Virus);
            strain.UniqueId = 4242;
            strain.Spread = VgSpread.Blood;
            key = strain.Key;
            var blood = new Solution("Blood", 5);
            disease.TagBlood(blood, r => r.Prototype == "Blood", [strain]);
            Assert.That(entMan.System<PuddleSystem>().TrySpillAt(At(grid, 0, 4), blood, out var splatter));
            Assert.That(disease.Contamination(splatter).ContainsKey(key), "the splatter carries the strain");

            // A shot's spray: blood flies three tiles east.
            human = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            floor.SprayBlood(human, Direction.East, 3, Color.Red, ["EEEE"]);
            Assert.That(OnTile(entMan, grid, 0, 0).Any(e =>
                entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "VgHitSplatter"), "the splatter flies");
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(Find(entMan, grid, 1, 0, "VgBloodSplatter"), Is.Not.Null, "blood along the way");
            Assert.That(Find(entMan, grid, 2, 0, "VgBloodSplatter"), Is.Not.Null);
            Assert.That(Find(entMan, grid, 5, 0, "VgBloodSplatter"), Is.Null, "not past its reach");
            Assert.That(entMan.GetComponent<VgCleanableComponent>(Find(entMan, grid, 1, 0, "VgBloodSplatter")!.Value).Dna,
                Does.Contain("EEEE"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MopSplashesMobs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = await Floor(pair);
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var user = entMan.SpawnEntity("MobHuman", At(grid, 0, 0));
            var target = entMan.SpawnEntity("MobHuman", At(grid, 1, 0));
            var mop = entMan.SpawnEntity("MopItem", At(grid, 0, 0));
            var absorbent = entMan.GetComponent<AbsorbentComponent>(mop);
            Assert.That(solutions.TryGetSolution(mop, absorbent.SolutionName, out var soln));
            solutions.TryAddSolution(soln!.Value, new Solution("Water", 5));

            // vg13 mop afterattack() on a mob: all of its contents on them.
            entMan.System<VgCleanableSystem>().SplashMob(user, (mop, absorbent), target);
            Assert.That(soln.Value.Comp.Solution.Volume.Float(), Is.Zero, "the mop is emptied over them");
        });

        await pair.CleanReturnAsync();
    }
}
