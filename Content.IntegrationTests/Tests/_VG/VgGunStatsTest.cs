using Content.Shared._VG.Armor;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared.Damage;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 projectile and gun stats (vgProjectile, vgGun) on SS14's ammo and guns.
/// </summary>
[TestFixture]
[TestOf(typeof(VgProjectileSystem))]
public sealed class VgGunStatsTest
{
    /// <summary>
    ///     A shot at the chest, again until it doesn't narrowly miss (vg13 miss chance).
    /// </summary>
    private static DamageSpecifier Hit(IEntityManager entMan, EntityUid shot, EntityUid target, EntityUid? source = null)
    {
        var armor = entMan.System<VgArmorSystem>();
        for (var i = 0; i < 50; i++)
        {
            if (armor.AimShot(shot, target, null, new DamageSpecifier(), source) is { } damage)
                return damage;
        }

        Assert.Fail("every shot missed");
        return new DamageSpecifier();
    }

    [Test]
    public async Task ShotsDoVg13Damage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var magnum = entMan.SpawnEntity("BulletMagnum", map.GridCoords);
            var damage = Hit(entMan, magnum, human);
            Assert.Multiple(() =>
            {
                Assert.That(damage.DamageDict[VgDamageTranslation.Brute].Float(), Is.EqualTo(60), "a .357's 60 brute");
                Assert.That(damage.VgArmor, Is.EqualTo(VgArmorType.Bullet));
            });

            // A hitscan is looked up by the beam, not the gun that fired it.
            var gun = entMan.SpawnEntity("WeaponLaserCarbine", map.GridCoords);
            var beam = entMan.SpawnEntity("RedHeavyLaser", map.GridCoords);
            var laser = Hit(entMan, gun, human, beam);
            Assert.Multiple(() =>
            {
                Assert.That(laser.DamageDict[VgDamageTranslation.Burn].Float(), Is.EqualTo(60), "a heavy laser's 60 burn");
                Assert.That(laser.VgArmor, Is.EqualTo(VgArmorType.Laser));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TasersStun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var electrode = entMan.SpawnEntity("BulletTaser", map.GridCoords);
            var damage = Hit(entMan, electrode, human);
            Assert.That(damage.GetTotal().Float(), Is.EqualTo(0), "an electrode does no damage");
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<StunnedComponent>(human), "stunned");
            Assert.That(entMan.HasComponent<KnockedDownComponent>(human), "and knocked down");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlowGunsFireAtVg13Rate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var rifle = entMan.SpawnEntity("WeaponSniperHristov", map.GridCoords);
            Assert.That(entMan.GetComponent<GunComponent>(rifle).FireRateModified, Is.EqualTo(1 / 3f).Within(0.001f),
                "the anti-materiel rifle fires once in vg13's three seconds");
        });

        await pair.CleanReturnAsync();
    }
}
