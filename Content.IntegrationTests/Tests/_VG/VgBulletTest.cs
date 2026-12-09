using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Guns;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 projectile flight (<see cref="VgBulletSystem"/>): a shot steps a tile at a time at its vg13 speed, passes
///     over a mob lying down unless that's who was clicked, never hits its shooter, and leaves vg13's impact.
/// </summary>
[TestFixture]
[TestOf(typeof(VgBulletSystem))]
public sealed class VgBulletTest
{
    private static float Damage(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<Content.Shared.Damage.Systems.DamageableSystem>()
            .GetTotalDamage((uid, entMan.GetComponent<DamageableComponent>(uid))).Float();
    }

    private sealed record Range(EntityUid Human, EntityUid Gun, EntityUid Far, EntityUid Near);

    private static async Task<Range> SetUp(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map)
    {
        var entMan = server.EntMan;
        Range range = null!;
        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = -2; x <= 8; x++)
            for (var y = -2; y <= 2; y++)
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);

            var human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var near = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            var far = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 6.5f, 0.5f));
            var gun = entMan.SpawnEntity("VgGunGlock", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun));
            range = new Range(human, gun, far, near);
        });
        await server.WaitRunTicks(40);
        return range;
    }

    private static void Shoot(IEntityManager entMan, Range range, EntityUid at)
    {
        var where = entMan.GetComponent<TransformComponent>(at).Coordinates;
        Assert.That(entMan.System<SharedGunSystem>().AttemptShoot(range.Human,
            (range.Gun, entMan.GetComponent<GunComponent>(range.Gun)), where, at));
    }

    [Test]
    public async Task ShotsStepTileByTile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var range = await SetUp(server, map);
        await server.WaitPost(() => entMan.DeleteEntity(range.Near));

        EntityUid shot = default;
        float before = 0;
        await server.WaitPost(() =>
        {
            before = Damage(entMan, range.Far);
            Shoot(entMan, range, range.Far);
            shot = entMan.EntityQuery<VgBulletComponent>().Select(b => b.Owner).Single();
        });

        // A .380 round: vg13 projectile_speed 0.5, a tile every 0.05 s. Its sprite is always in the middle of a tile.
        var xs = new List<float>();
        for (var i = 0; i < 12 && !entMan.Deleted(shot); i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() =>
            {
                if (entMan.TryGetComponent<TransformComponent>(shot, out var xform) && !entMan.IsQueuedForDeletion(shot))
                    xs.Add(entMan.System<SharedTransformSystem>().GetWorldPosition(xform).X);
            });
        }

        Assert.That(xs, Is.Not.Empty);
        Assert.That(xs, Has.All.Matches<float>(x => MathF.Abs(x - MathF.Floor(x) - 0.5f) < 0.01f), string.Join(", ", xs));
        Assert.That(xs.Last() - xs.First(), Is.GreaterThan(2f), "it moved several tiles");
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(shot), "spent on the target");
            Assert.That(Damage(entMan, range.Far), Is.GreaterThan(before + 8));
            Assert.That(Damage(entMan, range.Human), Is.LessThan(5), "not the shooter");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverTheFallenUnlessAimedAt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var range = await SetUp(server, map);

        float near = 0, far = 0;
        await server.WaitPost(() =>
        {
            entMan.System<Content.Shared._VG.Status.VgStatusSystem>().Knockdown(range.Near, 20);
        });
        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
        {
            Assert.That(entMan.GetComponent<RequireProjectileTargetComponent>(range.Near).Active, "lying down");
            near = Damage(entMan, range.Near);
            far = Damage(entMan, range.Far);
            Shoot(entMan, range, range.Far);
        });
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Damage(entMan, range.Near), Is.LessThan(near + 5), "the shot passed over the one lying down");
            Assert.That(Damage(entMan, range.Far), Is.GreaterThan(far + 8), "and hit the one behind");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "VgProjectileImpactMob"),
                Is.GreaterThan(0), "vg13's impact");
        });

        // Clicked on, the one lying down is hit. Wait out the shooter's click delay first.
        await server.WaitRunTicks(30);
        await server.WaitPost(() =>
        {
            near = Damage(entMan, range.Near);
            Shoot(entMan, range, range.Near);
        });
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(Damage(entMan, range.Near), Is.GreaterThan(near + 8), "aimed at, they're hit");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallsStopShots()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var range = await SetUp(server, map);

        float far = 0;
        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(range.Near);
            entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid, 3.5f, 0.5f));
            far = Damage(entMan, range.Far);
            Shoot(entMan, range, range.Far);
        });
        // Three tiles at 0.05 s each; the impact shows for 0.3 s.
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(Damage(entMan, range.Far), Is.LessThan(far + 5), "the wall took it");
            Assert.That(entMan.EntityQuery<VgBulletComponent>(), Is.Empty, "and it's gone");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "VgProjectileImpactSolid"),
                Is.GreaterThan(0), "vg13's impact on the wall");
        });

        await pair.CleanReturnAsync();
    }
}
