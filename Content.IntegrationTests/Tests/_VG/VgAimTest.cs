using Content.Shared._VG.Combat;
using Content.Shared._VG.Movement;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 guns: one shot a click, and gun mode's hold-ups (code/modules/projectiles/targeting.dm).
/// </summary>
[TestFixture]
[TestOf(typeof(VgAimSystem))]
public sealed class VgAimTest
{
    private static int Ammo(IEntityManager entMan, EntityUid gun)
    {
        var ev = new GetAmmoCountEvent();
        entMan.EventBus.RaiseLocalEvent(gun, ref ev);
        return ev.Count;
    }

    [Test]
    public async Task GunsAreVg13Guns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var gun = entMan.SpawnEntity("WeaponLaserCarbine", map.GridCoords);
            var comp = entMan.GetComponent<GunComponent>(gun);
            Assert.Multiple(() =>
            {
                Assert.That(comp.AvailableModes, Is.EqualTo(SelectiveFire.SemiAuto), "one shot a click");
                Assert.That(comp.MaxAngleModified.Theta, Is.EqualTo(0).Within(0.0001), "no spread");
                Assert.That(comp.FireRateModified, Is.LessThanOrEqualTo(2.5f + 0.001f), "no faster than delay_user");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoldingSomeoneUp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid gunman = default, victim = default, gun = default;

        await server.WaitPost(() =>
        {
            var mapSys = entMan.System<SharedMapSystem>();
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 10; x++)
            for (var y = 0; y < 5; y++)
            {
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            }
            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;

            gunman = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 1.5f, 2.5f));
            victim = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid, 5.5f, 2.5f));
            gun = entMan.SpawnEntity("WeaponLaserCarbine", new EntityCoordinates(map.Grid, 1.5f, 2.5f));
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(gunman, gun));
        });
        await server.WaitRunTicks(1);

        var startAmmo = 0;
        await server.WaitAssertion(() =>
        {
            var aim = entMan.System<VgAimSystem>();
            aim.ToggleSetting(gunman, VgAimSetting.GunMode);
            Assert.That(entMan.GetComponent<VgIntentComponent>(gunman).GunMode);

            // Clicking them aims instead of firing.
            startAmmo = Ammo(entMan, gun);
            Assert.That(aim.TryAim(gunman, gun, victim, entMan.GetComponent<TransformComponent>(victim).Coordinates), "aims");
            Assert.That(entMan.GetComponent<VgGunComponent>(gun).Targets, Does.Contain(victim));
            Assert.That(entMan.HasComponent<VgHeldUpComponent>(victim));

            // Moving in the first two seconds is let off.
            Assert.That(entMan.System<VgTileMovementSystem>().Step(victim, Direction.East, TimeSpan.FromSeconds(0.1)));
            Assert.That(Ammo(entMan, gun), Is.EqualTo(startAmmo), "two seconds to stop");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(3));
        await server.WaitAssertion(() =>
        {
            // After that, moving (walking isn't allowed) sets it off.
            Assert.That(entMan.System<VgTileMovementSystem>().Step(victim, Direction.West, TimeSpan.FromSeconds(0.1)));
            Assert.That(Ammo(entMan, gun), Is.EqualTo(startAmmo - 1), "fired by reflex");
            Assert.That(entMan.GetComponent<VgGunComponent>(gun).Targets, Does.Contain(victim), "and keeps aiming");

            // Gun mode off lets them go.
            entMan.System<VgAimSystem>().ToggleSetting(gunman, VgAimSetting.GunMode);
            Assert.That(entMan.GetComponent<VgGunComponent>(gun).Targets, Is.Empty);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgHeldUpComponent>(victim), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
