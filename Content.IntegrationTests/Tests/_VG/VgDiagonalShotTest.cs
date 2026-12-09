using Content.Shared._VG.Guns;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 shots take bresenham_step()'s staircase of tiles, so a diagonal shot meets only what is on those tiles: a
///     wall touching just a corner of the straight line doesn't stop it (it used to stop every diagonal shot fired
///     past a wall). The staircase steps along x first, so the walls beside it on that side do stop it.
/// </summary>
[TestFixture]
[TestOf(typeof(VgShotPathSystem))]
public sealed class VgDiagonalShotTest
{
    [TestCase(3, 3, "0,1", true, "VgGunGlock")]
    [TestCase(3, 3, "1,2", true, "VgGunGlock")]
    [TestCase(-3, 3, "0,1", true, "VgGunGlock")]
    [TestCase(3, -3, "0,-1", true, "VgGunGlock")]
    [TestCase(3, 3, "1,0", false, "VgGunGlock")]
    [TestCase(3, 3, "2,1", false, "VgGunGlock")]
    [TestCase(1, 1, "1,0;0,1", false, "VgGunGlock")]
    [TestCase(3, 1, "2,0", true, "VgGunGlock")]
    [TestCase(3, 1, "1,1", false, "VgGunGlock")]
    [TestCase(3, 3, "0,1", true, "VgGunLaser")]
    [TestCase(3, 3, "1,2", true, "VgGunLaser")]
    [TestCase(3, 3, "1,0", false, "VgGunLaser")]
    public async Task DiagonalShotsFollowVg13Tiles(int tx, int ty, string walls, bool hits, string gunId)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        EntityUid human = default, gun = default, target = default;

        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -5; x <= 5; x++)
            for (var y = -5; y <= 5; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            foreach (var wall in walls.Split(';'))
            {
                var xy = wall.Split(',');
                entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid, int.Parse(xy[0]) + 0.5f, int.Parse(xy[1]) + 0.5f));
            }

            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            target = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, tx + 0.5f, ty + 0.5f));
            gun = entMan.SpawnEntity(gunId, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun));
        });
        await server.WaitRunTicks(40);

        float before = 0;
        await server.WaitPost(() =>
        {
            before = Damage(entMan, target);
            var where = entMan.GetComponent<TransformComponent>(target).Coordinates;
            Assert.That(entMan.System<SharedGunSystem>().AttemptShoot(human, (gun, entMan.GetComponent<GunComponent>(gun)), where, target));
        });
        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            // Vacuum barotrauma meanwhile is a point or two; a shot is ten or more.
            var taken = Damage(entMan, target) - before;
            if (hits)
                Assert.That(taken, Is.GreaterThan(8f), "the shot gets past the wall");
            else
                Assert.That(taken, Is.LessThan(8f), "the wall on vg13's path stops the shot");
        });

        await pair.CleanReturnAsync();
    }

    private static float Damage(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<Content.Shared.Damage.Systems.DamageableSystem>()
            .GetTotalDamage((uid, entMan.GetComponent<DamageableComponent>(uid))).Float();
    }
}
