#nullable enable
using Content.Shared._VG.Movement;
using Content.Shared.Atmos.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 movement odds and ends: jetpack thrust and stabilisation, loose things drifting in zero-g, tiny mobs not
///     pushing, wheelchairs pushed by hand.
/// </summary>
[TestFixture]
[TestOf(typeof(VgTileMovementSystem))]
public sealed class VgMovementLeftoversTest
{
    private static async Task<(Content.IntegrationTests.Pair.TestPair Pair, Entity<MapGridComponent> Grid)> Floor(bool gravity)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 16; x++)
            {
                for (var y = 0; y < 3; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            if (gravity)
            {
                var grav = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
                grav.Inherent = true;
                grav.Enabled = true;
            }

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
    public async Task JetpacksThrustOnGasAndStabiliseOnlyWhenSwitchedOn()
    {
        var (pair, grid) = await Floor(gravity: false);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var jetpacks = entMan.System<VgJetpackSystem>();

        EntityUid human = default, jetpack = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            jetpack = entMan.SpawnEntity("JetpackBlueFilled", At(grid, 1, 1));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(jetpacks.Thrusts(human, false), Is.False, "no jetpack, no thrust");
            Assert.That(entMan.System<InventorySystem>().TryEquip(human, jetpack, "back", force: true));
            entMan.System<SharedJetpackSystem>().SetEnabled(jetpack, true, human);

            var tank = entMan.GetComponent<GasTankComponent>(jetpack);
            var before = tank.Air.TotalMoles;
            Assert.That(jetpacks.Thrusts(human, false), "a jetpack that's on thrusts");
            Assert.That(tank.Air.TotalMoles, Is.EqualTo(before - VgJetpackSystem.ThrustMoles).Within(0.0001f), "taking 0.01 mol");
            Assert.That(jetpacks.Thrusts(human, true), Is.False, "it doesn't stop a drift without stabilisation");

            entMan.GetComponent<VgJetpackComponent>(jetpack).Stabilization = true;
            Assert.That(jetpacks.Thrusts(human, true), "with stabilisation it does");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A playtest bug: vg13's space tiles and lattice belong to the station's grid, which has gravity, so SS14's
    ///     "no jetpacks on a grid with gravity" rule wouldn't switch one on there, and switched it off on stepping back.
    /// </summary>
    [Test]
    public async Task JetpacksWorkOnAStationWithGravity()
    {
        var (pair, grid) = await Floor(gravity: true);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var jetpacks = entMan.System<SharedJetpackSystem>();

        EntityUid human = default, jetpack = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            jetpack = entMan.SpawnEntity("JetpackBlueFilled", At(grid, 1, 1));
            Assert.That(entMan.System<InventorySystem>().TryEquip(human, jetpack, "back", force: true));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var toggle = new Content.Shared.Movement.Events.ToggleJetpackEvent { Performer = human };
            entMan.EventBus.RaiseLocalEvent(jetpack, toggle);
            Assert.That(entMan.HasComponent<Content.Shared.Movement.Components.ActiveJetpackComponent>(jetpack), "it switches on standing on the station");

            // Off the grid into space and back on.
            var xforms = entMan.System<SharedTransformSystem>();
            var mapUid = entMan.GetComponent<TransformComponent>(grid).MapUid!.Value;
            xforms.SetCoordinates(human, new EntityCoordinates(mapUid, new System.Numerics.Vector2(40, 40)));
            xforms.SetCoordinates(human, At(grid, 2, 1));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<Content.Shared.Movement.Components.ActiveJetpackComponent>(jetpack), "and stays on coming back aboard");
            Assert.That(entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(human).BodyStatus,
                Is.EqualTo(Robust.Shared.Physics.Components.BodyStatus.OnGround), "without floating over the floor");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A playtest bug: space wind (an SS14 impulse) left a mob between tiles, off vg13's tile grid. vg13 mobs are
    ///     always on a turf: once nothing flies it, it's put back on the tile it's over.
    /// </summary>
    [Test]
    public async Task MobsPushedOffCentreGoBackOnATile()
    {
        var (pair, grid) = await Floor(gravity: true);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid human = default;
        await server.WaitPost(() =>
        {
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 3.85f, 1.2f));
            entMan.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>().SetLinearVelocity(human, new System.Numerics.Vector2(4, 0));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1));

        await server.WaitAssertion(() =>
        {
            var local = entMan.GetComponent<TransformComponent>(human).LocalPosition;
            Assert.That(local.X - MathF.Floor(local.X), Is.EqualTo(0.5f).Within(0.01f), $"on a tile centre: {local}");
            Assert.That(local.Y - MathF.Floor(local.Y), Is.EqualTo(0.5f).Within(0.01f), $"on a tile centre: {local}");
            Assert.That(entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(human).LinearVelocity.Length(), Is.LessThan(0.1f), "and stopped");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A mob squeezed past a wall's edge (an SS14 physics throw into it) settles on the open tile beside the wall, not
    ///     inside it, where physics would push it out the far side.
    /// </summary>
    [Test]
    public async Task MobsSqueezedIntoAWallSettleBesideIt()
    {
        var (pair, grid) = await Floor(gravity: true);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;

        EntityUid human = default;
        await server.WaitPost(() =>
        {
            entMan.SpawnEntity("WallReinforced", At(grid, 5, 1));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 5.08f, 1.5f));
            entMan.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>().SetLinearVelocity(human, new System.Numerics.Vector2(20, 0));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1));

        await server.WaitAssertion(() =>
        {
            var local = entMan.GetComponent<TransformComponent>(human).LocalPosition;
            Assert.That(local.X, Is.EqualTo(4.5f).Within(0.01f), $"beside the wall: {local}");
            Assert.That(local.Y, Is.EqualTo(1.5f).Within(0.01f), $"beside the wall: {local}");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LooseThingsPushedIntoZeroGDrift()
    {
        var (pair, grid) = await Floor(gravity: false);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var tile = entMan.System<VgTileMovementSystem>();

        EntityUid crate = default;
        await server.WaitPost(() =>
        {
            crate = entMan.SpawnEntity("CrateGenericSteel", At(grid, 1, 1));
        });
        await server.WaitRunTicks(2);
        await server.WaitPost(() => Assert.That(tile.Step(crate, Direction.East, TimeSpan.FromSeconds(0.2))));

        // A tile every half second.
        await server.WaitRunTicks(pair.SecondsToTicks(50 / 30f));
        await server.WaitAssertion(() =>
        {
            Assert.That(TileOf(entMan, grid, crate).X, Is.GreaterThanOrEqualTo(4), "it carries on drifting the way it was pushed");
            Assert.That(TileOf(entMan, grid, crate).Y, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TinyMobsDontPushAndWheelchairsGoByHand()
    {
        var (pair, grid) = await Floor(gravity: true);
        await using var _ = pair;
        var server = pair.Server;
        var entMan = server.EntMan;
        var tile = entMan.System<VgTileMovementSystem>();

        EntityUid mouse = default, human = default, crate = default;
        await server.WaitPost(() =>
        {
            mouse = entMan.SpawnEntity("MobMouse", At(grid, 1, 0));
            crate = entMan.SpawnEntity("CrateGenericSteel", At(grid, 2, 0));
            human = entMan.SpawnEntity("MobHuman", At(grid, 1, 2));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(tile.Tiny(mouse), "a mouse is vg13 SIZE_TINY");
            Assert.That(tile.Tiny(human), Is.False);
            tile.Step(mouse, Direction.East, TimeSpan.FromSeconds(0.2));
            Assert.That(TileOf(entMan, grid, crate), Is.EqualTo(new Vector2i(2, 0)), "a mouse doesn't push a crate");

            // vg13 CheckSlip(): simple animals never slip; the slip is handled (and nothing happens).
            var puddle = entMan.SpawnEntity("Puddle", At(grid, 3, 1));
            var solutions = entMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(puddle, entMan.GetComponent<Content.Shared.Fluids.Components.PuddleComponent>(puddle).SolutionName, out var soln));
            solutions.TryAddSolution(soln!.Value, new Content.Shared.Chemistry.Components.Solution("Water", 20));
            var slippery = entMan.GetComponent<Content.Shared.Slippery.SlipperyComponent>(puddle);
            Assert.That(entMan.System<Content.Shared._VG.Slip.VgSlipSystem>().TrySlip(puddle, slippery, mouse), "a mouse's slip is vg13's: none");
            Assert.That(entMan.HasComponent<Content.Shared.Stunnable.KnockedDownComponent>(mouse), Is.False);

            Assert.That(tile.WheelchairHands(human), Is.EqualTo(4), "two empty hands");
            var crowbar = entMan.SpawnEntity("Crowbar", At(grid, 1, 2));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, crowbar));
            Assert.That(tile.WheelchairHands(human), Is.EqualTo(3), "one empty, one full");
        });

        await pair.CleanReturnAsync();
    }
}
