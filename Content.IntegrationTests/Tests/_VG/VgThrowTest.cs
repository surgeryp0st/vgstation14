using System.Numerics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Status;
using System.Collections.Generic;
using Content.Shared.FixedPoint;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 throw_at(): throws go tile by tile, hit what's in the way, and land on a tile.
/// </summary>
[TestFixture]
[TestOf(typeof(VgTileMovementSystem))]
public sealed class VgThrowTest
{
    private static void Floor(IEntityManager entMan, Entity<MapGridComponent> grid, ITileDefinitionManager tiles, bool gravity = true)
    {
        var plating = new Tile(tiles["Plating"].TileId);
        var map = entMan.System<SharedMapSystem>();
        for (var x = 0; x < 16; x++)
        for (var y = 0; y < 8; y++)
        {
            map.SetTile(grid, grid.Comp, new Vector2i(x, y), plating);
        }

        var comp = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
        comp.Inherent = true;
        comp.Enabled = gravity;
    }

    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    private static Vector2 Pos(IEntityManager entMan, EntityUid uid) => entMan.GetComponent<TransformComponent>(uid).LocalPosition;

    [Test]
    public async Task ThrowsGoTileByTile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid thrower = default, landing = default, atWall = default, atMob = default, overLying = default, standing = default, lying = default;
        EntityUid slanted = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            entMan.SpawnEntity("WallSolid", At(map.Grid, 6, 3));
            standing = entMan.SpawnEntity("MobHuman", At(map.Grid, 5, 5));
            lying = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 7));
            entMan.System<VgStatusSystem>().Paralyse(lying, 100);

            var throwing = entMan.System<ThrowingSystem>();
            landing = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 1));
            atWall = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 3));
            atMob = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 5));
            overLying = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 7));

            // Four tiles east, onto open floor; at a wall three tiles off; at someone standing; past someone lying.
            // Turned in the hand before it's thrown: vg13 draws an item one way, and nothing spins in flight.
            entMan.System<SharedTransformSystem>().SetLocalRotation(landing, Angle.FromDegrees(70));
            Assert.That(throwing.TryThrow(landing, new Vector2(4.2f, 0.1f), user: thrower));
            // On a slant: vg13's line, a cardinal step at a time.
            slanted = entMan.SpawnEntity("Crowbar", At(map.Grid, 9, 0));
            Assert.That(throwing.TryThrow(slanted, new Vector2(3, 3), user: thrower));
            Assert.That(throwing.TryThrow(atWall, new Vector2(8, 0), user: thrower));
            Assert.That(throwing.TryThrow(atMob, new Vector2(8, 0), user: thrower));
            Assert.That(throwing.TryThrow(overLying, new Vector2(6, 0), user: thrower));
        });

        // A second is plenty at 20 tiles a second.
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Pos(entMan, landing), Is.EqualTo(new Vector2(5.5f, 1.5f)), "lands on the clicked tile, at its centre");
                Assert.That(entMan.HasComponent<ThrownItemComponent>(landing), Is.False, "and the throw is over");
                Assert.That(entMan.GetComponent<TransformComponent>(landing).LocalRotation.Theta, Is.EqualTo(0).Within(0.001), "upright, not spun");
                Assert.That(entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(landing).AngularVelocity, Is.EqualTo(0f), "and not spinning");
                Assert.That(Pos(entMan, atWall), Is.EqualTo(new Vector2(4.5f, 3.5f)), "stops at the wall and bounces back a tile");
                Assert.That(Pos(entMan, atMob), Is.EqualTo(new Vector2(5.5f, 5.5f)), "lands under the person standing in the way");
                Assert.That(Pos(entMan, overLying), Is.EqualTo(new Vector2(7.5f, 7.5f)), "flies over someone lying down");
                Assert.That(Pos(entMan, slanted), Is.EqualTo(new Vector2(12.5f, 3.5f)), "a slanted throw lands where it was aimed");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 hitby(): a thrown ID opens the airlock it has access to and is denied by one it hasn't, a thrown pie
    ///     splats in the face it hits and is a smudge where it lands, and a throw never ends up past a wall.
    /// </summary>
    [Test]
    public async Task ThrownThingsHit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid thrower = default, victim = default, pie = default, goodDoor = default, badDoor = default, hurt = default;
        var walled = new List<EntityUid>();
        FixedPoint2 before = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var power = entMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>();
            var throwing = entMan.System<ThrowingSystem>();
            var hands = entMan.System<Content.Server.Hands.Systems.HandsSystem>();
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));

            goodDoor = entMan.SpawnEntity("AirlockEngineeringLocked", At(map.Grid, 5, 1));
            badDoor = entMan.SpawnEntity("AirlockEngineeringLocked", At(map.Grid, 5, 3));
            power.SetNeedsPower(goodDoor, false);
            power.SetNeedsPower(badDoor, false);
            var good = entMan.SpawnEntity("CEIDCard", At(map.Grid, 1, 1));
            var bad = entMan.SpawnEntity("PassengerIDCard", At(map.Grid, 1, 3));
            Assert.That(throwing.TryThrow(good, new Vector2(6, 0), user: thrower));
            Assert.That(throwing.TryThrow(bad, new Vector2(6, 0), user: thrower));

            victim = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 5));
            pie = entMan.SpawnEntity("VgFoodPie", At(map.Grid, 1, 5));
            Assert.That(throwing.TryThrow(pie, new Vector2(6, 0), user: thrower));

            // vg13 throwforce: a toolbox is 10, at throw_speed 1 that's 10 * 1/5 brute.
            hurt = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 7));
            before = entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(hurt);
            var toolbox = entMan.SpawnEntity("VgToolboxMechanical", At(map.Grid, 1, 7));
            Assert.That(throwing.TryThrow(toolbox, new Vector2(6, 0), user: thrower));

            // A wall of walls at x = 12, and things thrown at it from every tile and slant nearby.
            for (var y = 0; y < 8; y++)
            {
                entMan.SpawnEntity("WallSolid", At(map.Grid, 12, y));
            }

            for (var y = 0; y < 8; y++)
            for (var dy = -5; dy <= 5; dy++)
            {
                // Off the floor there's no gravity and no wall: keep to throws that stay on it.
                if (y + dy < 0 || y + dy > 7)
                    continue;

                var item = entMan.SpawnEntity("Crowbar", At(map.Grid, 8 + y % 4, y));
                walled.Add(item);
                Assert.That(throwing.TryThrow(item, new Vector2(7, dy + 0.3f), user: thrower));
            }
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var good = entMan.GetComponent<Content.Shared.Doors.Components.DoorComponent>(goodDoor).State;
                var bad = entMan.GetComponent<Content.Shared.Doors.Components.DoorComponent>(badDoor).State;
                Assert.That(good, Is.EqualTo(Content.Shared.Doors.Components.DoorState.Opening).Or.EqualTo(Content.Shared.Doors.Components.DoorState.Open),
                    "an ID with access opens the airlock it's thrown at");
                Assert.That(bad, Is.EqualTo(Content.Shared.Doors.Components.DoorState.Closed).Or.EqualTo(Content.Shared.Doors.Components.DoorState.Denying),
                    "one without doesn't");

                Assert.That(entMan.HasComponent<Content.Shared._VG.Kitchen.VgPiedComponent>(victim), "the pie splats in the face it hits");
                Assert.That(entMan.Deleted(pie), "and is gone");
                var smudges = 0;
                var query = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (meta.EntityPrototype?.ID == "VgPieSmudge" && xform.LocalPosition == new Vector2(4.5f, 5.5f))
                        smudges++;
                }
                Assert.That(smudges, Is.EqualTo(1), "leaving a smudge under them");

                // The map is a vacuum, which hurts too: the thrower takes that and nothing else.
                var damageable = entMan.System<Content.Shared.Damage.Systems.DamageableSystem>();
                var taken = damageable.GetTotalDamage(hurt) - before - damageable.GetTotalDamage(thrower);
                Assert.That(taken.Float(), Is.EqualTo(2f).Within(0.01f), "throwforce times a fifth of the throw speed");

                foreach (var item in walled)
                {
                    Assert.That(Pos(entMan, item).X, Is.LessThan(12f), "nothing gets past the wall");
                    Assert.That(entMan.HasComponent<ThrownItemComponent>(item), Is.False);
                }
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 throw_item(): a throw from the hand goes at the turf clicked, as far as the item's throw_range.
    /// </summary>
    /// <summary>
    ///     vg13 /mob/living/carbon/hitby() and the momentum code in /mob/living/hitby(): throw mode catches, a hit at
    ///     EMBED_THROWING_SPEED staggers, a pointed thing pins to a wall, and sport drink makes a stronger arm.
    /// </summary>
    [Test]
    public async Task CatchingStaggerAndPins()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var combat = entMan.System<Content.Shared._VG.Combat.VgCombatSystem>();
        var hands = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
        var tile = entMan.System<VgTileMovementSystem>();
        EntityUid thrower = default, catcher = default, pieCatcher = default, crowbar = default, pie = default, staggered = default, pinned = default, spear = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var throwing = entMan.System<ThrowingSystem>();
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));

            catcher = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 1));
            combat.SetThrowMode(catcher, true);
            Assert.That(combat.InThrowMode(catcher), "throw mode goes on");
            crowbar = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 1));
            Assert.That(throwing.TryThrow(crowbar, new Vector2(6, 0), user: thrower));

            pieCatcher = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 3));
            combat.SetThrowMode(pieCatcher, true);
            pie = entMan.SpawnEntity("VgFoodPie", At(map.Grid, 1, 3));
            Assert.That(throwing.TryThrow(pie, new Vector2(6, 0), user: thrower));

            // Hit at vg13's EMBED_THROWING_SPEED: staggers a tile the way the thing was going.
            staggered = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 5));
            var rock = entMan.SpawnEntity("Crowbar", At(map.Grid, 4, 5));
            var hit = new VgThrowImpactEvent(rock, staggered, thrower, 20f, Direction.East);
            entMan.EventBus.RaiseLocalEvent(staggered, ref hit);
            Assert.That(hit.Caught, Is.False);

            // Pinned to the wall two tiles on by what's stuck in them.
            entMan.SpawnEntity("WallSolid", At(map.Grid, 12, 7));
            pinned = entMan.SpawnEntity("MobHuman", At(map.Grid, 10, 7));
            spear = entMan.SpawnEntity("Crowbar", At(map.Grid, 10, 7));
            entMan.System<Content.Server._VG.Combat.VgPinSystem>().TryPin(pinned, spear, Direction.East);

            // vg13 get_strength(): a sportiness of 5 is a level of strength, half again the throw.
            Assert.That(tile.ThrowMult(thrower), Is.EqualTo(1f));
            var blood = entMan.GetComponent<Content.Shared.Body.Components.BloodstreamComponent>(thrower);
            var solutions = entMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            Assert.That(solutions.ResolveSolution(thrower, blood.BloodSolutionName, ref blood.BloodSolution, out _));
            solutions.TryAddReagent(blood.BloodSolution!.Value, "sportdrink", FixedPoint2.New(5), out _);
            Assert.That(tile.ThrowMult(thrower), Is.EqualTo(1.5f), "sport drink in the blood throws further");
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(hands.IsHolding(catcher, crowbar), "someone in throw mode catches what's thrown at them");
                Assert.That(combat.InThrowMode(catcher), Is.False, "and throw mode goes off");
                Assert.That(entMan.HasComponent<ThrownItemComponent>(crowbar), Is.False);
                var damageable = entMan.System<Content.Shared.Damage.Systems.DamageableSystem>();
                Assert.That(damageable.GetTotalDamage(catcher), Is.EqualTo(damageable.GetTotalDamage(pieCatcher)), "a caught thing doesn't hurt");

                Assert.That(hands.IsHolding(pieCatcher, pie), "a caught pie is a pie in the hand");
                Assert.That(entMan.HasComponent<Content.Shared._VG.Kitchen.VgPiedComponent>(pieCatcher), Is.False, "not one in the face");

                Assert.That(Pos(entMan, staggered), Is.EqualTo(new Vector2(5.5f, 5.5f)), "a hit at speed 20 staggers a tile on");

                Assert.That(Pos(entMan, pinned), Is.EqualTo(new Vector2(11.5f, 7.5f)), "pinned against the wall");
                Assert.That(entMan.HasComponent<VgPinnedComponent>(pinned));
                Assert.That(entMan.System<Content.Shared.ActionBlocker.ActionBlockerSystem>().CanMove(pinned), Is.False, "and going nowhere");
                var yanked = new VgYankedOutEvent(spear);
                entMan.EventBus.RaiseLocalEvent(pinned, ref yanked);
                Assert.That(entMan.HasComponent<VgPinnedComponent>(pinned), Is.False, "until it's ripped out");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HandThrowsUseItemRange()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid thrower = default, toolbox = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            toolbox = entMan.SpawnEntity("AirTankFilled", At(map.Grid, 1, 1));
            var hands = entMan.System<Content.Server.Hands.Systems.HandsSystem>();
            Assert.That(hands.TryPickupAnyHand(thrower, toolbox));
            Assert.That(hands.ThrowHeldItem(thrower, At(map.Grid, 14, 1)));
        });

        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            var range = entMan.System<VgTileMovementSystem>().ThrowStats(toolbox)!.Range;
            Assert.That(Pos(entMan, toolbox), Is.EqualTo(new Vector2(1.5f + range, 1.5f)), "an air tank goes its throw_range (4) and no further");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZeroGravityThrowsFlyOn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs, gravity: false);
            entMan.SpawnEntity("WallSolid", At(map.Grid, 12, 2));
            item = entMan.SpawnEntity("Crowbar", At(map.Grid, 1, 2));
            // Aimed two tiles off: with no gravity it carries on to the wall.
            Assert.That(entMan.System<ThrowingSystem>().TryThrow(item, new Vector2(2, 0)));
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Pos(entMan, item), Is.EqualTo(new Vector2(11.5f, 2.5f)), "flew on until the wall");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConveyorsStepItems()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var belt = entMan.SpawnEntity("ConveyorBelt", At(map.Grid, 4, 4));
            var conveyor = entMan.GetComponent<Content.Shared.Conveyor.ConveyorComponent>(belt);
            conveyor.State = Content.Shared.Conveyor.ConveyorState.Forward;
            conveyor.Powered = true;
            item = entMan.SpawnEntity("Crowbar", At(map.Grid, 4, 4));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            var moved = Pos(entMan, item) - new Vector2(4.5f, 4.5f);
            Assert.That(moved.Length(), Is.EqualTo(1f).Within(0.01f), "a whole tile off the one-tile belt");
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    ///     Physics throws (vg.tile_throws off, the default): SS14 flies the thing, vg13's hitby() is what it does to what
    ///     it hits, and nothing flies faster than vg.max_physics_speed or ends up past a wall, a mob included.
    /// </summary>
    [Test]
    public async Task PhysicsThrowsHitAsVg13()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, false));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid thrower = default, target = default, toolbox = default, flung = default, crowbar = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            thrower = entMan.SpawnEntity("MobHuman", At(map.Grid, 1, 1));
            target = entMan.SpawnEntity("MobHuman", At(map.Grid, 4, 1));
            for (var y = 3; y < 8; y++)
                entMan.SpawnEntity("WallSolid", At(map.Grid, 6, y));

            var throwing = entMan.System<ThrowingSystem>();
            toolbox = entMan.SpawnEntity("ToolboxMechanicalFilled", At(map.Grid, 1, 1));
            Assert.That(throwing.TryThrow(toolbox, new Vector2(5, 0), user: thrower));
            var comp = entMan.GetComponent<VgThrownComponent>(toolbox);
            Assert.That(comp.Physics, "a physics throw marked for vg13's hits");

            // Flung hard at a wall: a mob and an item.
            flung = entMan.SpawnEntity("MobHuman", At(map.Grid, 3, 5));
            crowbar = entMan.SpawnEntity("Crowbar", At(map.Grid, 3, 4));
            Assert.That(throwing.TryThrow(flung, new Vector2(10, 0), baseThrowSpeed: 60f, user: null));
            Assert.That(throwing.TryThrow(crowbar, new Vector2(10, 0), baseThrowSpeed: 60f, user: null));
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var body = entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(crowbar);
            Assert.That(body.LinearVelocity.Length(), Is.LessThanOrEqualTo(30.01f), "capped");
        });

        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(target), Is.GreaterThan(FixedPoint2.Zero), "the toolbox hit as vg13's hitby()");
            Assert.That(entMan.HasComponent<VgThrownComponent>(toolbox), Is.False, "the throw is over");
            Assert.That(Pos(entMan, toolbox).X, Is.LessThan(5.5f), "it came down at the mob it hit");
            Assert.That(Pos(entMan, flung).X, Is.LessThan(6f), "the mob didn't go through the wall");
            Assert.That(Pos(entMan, crowbar).X, Is.LessThan(6f), "nor did the crowbar");
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    ///     At the speed cap nothing gets past even a thin directional window, and a mob flung into a wall above SS14's
    ///     high-speed impact threshold still takes its damage.
    /// </summary>
    [Test]
    public async Task FastThrowsStayOutsideAndHurt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, false));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var flung = new List<EntityUid>();
        EntityUid slammed = default, control = default;

        await server.WaitPost(() =>
        {
            Floor(entMan, map.Grid, tileDefs);
            var throwing = entMan.System<ThrowingSystem>();
            for (var y = 0; y < 4; y++)
            {
                var window = entMan.SpawnEntity("VgWindowReinforcedDirectional", At(map.Grid, 10, y));
                entMan.System<SharedTransformSystem>().SetLocalRotation(window, Angle.FromDegrees(90));
                var thing = entMan.SpawnEntity(y % 2 == 0 ? "Crowbar" : "MobHuman", At(map.Grid, 2, y));
                Assert.That(throwing.TryThrow(thing, new Vector2(20, 0), baseThrowSpeed: 90f, compensateFriction: false));
                flung.Add(thing);
            }

            entMan.SpawnEntity("WallSolid", At(map.Grid, 8, 6));
            slammed = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 6));
            control = entMan.SpawnEntity("MobHuman", At(map.Grid, 2, 7));
            Assert.That(throwing.TryThrow(slammed, new Vector2(20, 0), baseThrowSpeed: 28f, compensateFriction: false));
        });

        await server.WaitRunTicks(120);
        await server.WaitAssertion(() =>
        {
            foreach (var thing in flung)
                Assert.That(Pos(entMan, thing).X, Is.LessThan(11f), $"{entMan.ToPrettyString(thing)} stayed this side of the window");
            Assert.That(Pos(entMan, slammed).X, Is.LessThan(8f));
            Assert.That(entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(slammed),
                Is.GreaterThan(entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(control)),
                "slammed into the wall at more than 20 tiles a second");
        });

        await pair.CleanReturnAsync();
    }
}
