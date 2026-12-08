using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.Guns;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's own guns (<see cref="VgFirearmComponent"/>): magazines, pumping, unloading and icon states.
/// </summary>
[TestFixture]
[TestOf(typeof(VgFirearmComponent))]
public sealed class VgFirearmTest
{
    private static int Rounds(IEntityManager entMan, EntityUid gun)
    {
        var ev = new GetAmmoCountEvent();
        entMan.EventBus.RaiseLocalEvent(gun, ref ev);
        return ev.Count;
    }

    private static string State(IEntityManager entMan, EntityUid gun)
    {
        entMan.System<SharedAppearanceSystem>().TryGetData<string>(gun, VgFirearmVisuals.State, out var state);
        return state;
    }

    private static bool Shoot(IEntityManager entMan, EntityUid user, EntityUid gun)
    {
        var where = new EntityCoordinates(user, new System.Numerics.Vector2(3, 0));
        return entMan.System<SharedGunSystem>().AttemptShoot(user, (gun, entMan.GetComponent<GunComponent>(gun)), where);
    }

    /// <summary>
    ///     A magazine gun spawns with a round chambered out of its magazine; using it in hand takes the magazine out,
    ///     then the chambered round; a new magazine chambers a round as it goes in.
    /// </summary>
    [Test]
    public async Task MagazinesGoInAndOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default, gun = default, magazine = default, target = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunGlock", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var guns = entMan.System<SharedGunSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(guns.GetChamberEntity(gun), Is.Not.Null, "a round is chambered");
                Assert.That(Rounds(entMan, gun), Is.EqualTo(10), "ten rounds: nine in the magazine and one chambered");
                Assert.That(State(entMan, gun), Is.EqualTo("secglock"));
            });

            magazine = containers.GetContainer(gun, SharedGunSystem.MagazineSlot).ContainedEntities.Single();
            interaction.UseInHandInteraction(human, gun);
            Assert.Multiple(() =>
            {
                Assert.That(containers.GetContainer(gun, SharedGunSystem.MagazineSlot).ContainedEntities, Is.Empty, "the magazine is out");
                Assert.That(entMan.System<SharedHandsSystem>().IsHolding(human, magazine), "and in the other hand");
                Assert.That(Rounds(entMan, gun), Is.EqualTo(1), "the chambered round stays");
                Assert.That(State(entMan, gun), Is.EqualTo("secglock"));
            });

            interaction.UseInHandInteraction(human, gun);
            Assert.Multiple(() =>
            {
                Assert.That(Rounds(entMan, gun), Is.EqualTo(0), "unloaded");
                Assert.That(State(entMan, gun), Is.EqualTo("secglock-e"), "the empty icon");
            });

            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(gun, SharedGunSystem.MagazineSlot, magazine, human), "magazine back in");
            Assert.Multiple(() =>
            {
                Assert.That(guns.GetChamberEntity(gun), Is.Not.Null, "which chambers a round");
                Assert.That(Rounds(entMan, gun), Is.EqualTo(9));
                Assert.That(State(entMan, gun), Is.EqualTo("secglock"));
            });

        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            target = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(2, 0)));
            Assert.That(Shoot(entMan, human, gun), "it fires");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(8));
        });
        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            var hit = entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(target).DamageDict.GetValueOrDefault("Brute");
            var own = entMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(human).DamageDict.GetValueOrDefault("Brute");
            Assert.Multiple(() =>
            {
                Assert.That(hit.Float(), Is.GreaterThan(0), "the bullet hits who it was shot at");
                // The test map is a vacuum, which bruises a little.
                Assert.That(own.Float(), Is.LessThan(10), "and not the shooter");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A pump shotgun only clicks until it's pumped, and needs pumping again after each shot.
    /// </summary>
    [Test]
    public async Task ShotgunsNeedPumping()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default, gun = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunShotgun", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(4), "four shells");
            Assert.That(Shoot(entMan, human, gun), Is.False, "not pumped: only a click");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(4));
            entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).Pumped, "pumped");
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(Shoot(entMan, human, gun), "pumped: it fires");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(3));
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).Pumped, Is.False, "and needs pumping again");
        });
        await server.WaitRunTicks(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(Shoot(entMan, human, gun), Is.False);
            Assert.That(Rounds(entMan, gun), Is.EqualTo(3));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     A revolver keeps its spent casings; using it in hand empties the cylinder.
    /// </summary>
    [Test]
    public async Task RevolversEmpty()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default, gun = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunDetective", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(6));
            Assert.That(Shoot(entMan, human, gun), "it fires");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(6), "the spent casing stays in the cylinder");
            entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            Assert.That(Rounds(entMan, gun), Is.EqualTo(0), "emptied");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     The energy gun starts on stun with ten shots; using it in hand switches it to kill, and a shot takes a
    ///     tenth of its cell.
    /// </summary>
    [Test]
    public async Task EnergyGunsSwitchModes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default, gun = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunEnergy", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var battery = entMan.GetComponent<BatteryAmmoProviderComponent>(gun);
            Assert.Multiple(() =>
            {
                Assert.That(Rounds(entMan, gun), Is.EqualTo(10));
                Assert.That(battery.Prototype.Id, Is.EqualTo("VgProjectileEnergyElectrode"), "set to stun");
            });

            entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            Assert.That(battery.Prototype.Id, Is.EqualTo("VgProjectileBeam"), "set to kill");
            Assert.That(entMan.GetComponent<GunComponent>(gun).SoundGunshotModified, Is.Not.EqualTo(entMan.GetComponent<GunComponent>(gun).SoundGunshot), "with the laser's sound");

            Assert.That(Shoot(entMan, human, gun), "it fires");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(9));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     Every vg13 gun that spawns loaded fires.
    /// </summary>
    [Test]
    public async Task EveryGunFires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var ids = protos.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.Components.ContainsKey("VgFirearm"))
            .Select(p => p.ID)
            .OrderBy(id => id)
            .ToList();
        Assert.That(ids, Is.Not.Empty);

        var failed = new List<string>();
        foreach (var id in ids)
        {
            EntityUid human = default, gun = default;
            var loaded = false;
            await server.WaitAssertion(() =>
            {
                Assert.That(!entMan.Deleted(map.Grid), $"grid gone before {id}: {string.Join("; ", failed)}");
                human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                gun = entMan.SpawnEntity(id, map.GridCoords);
                Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), $"{id}: picked up");
            });
            await server.WaitRunTicks(5);
            await server.WaitAssertion(() =>
            {
                loaded = Rounds(entMan, gun) > 0;
                if (entMan.GetComponent<VgFirearmComponent>(gun).Pump)
                    entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            });
            await server.WaitRunTicks(40);
            await server.WaitAssertion(() =>
            {
                if (loaded && !Shoot(entMan, human, gun))
                {
failed.Add(id);
                }
            });
            // Let the shot fly off before the shooter goes.
            await server.WaitRunTicks(20);
            await server.WaitAssertion(() =>
            {
                entMan.DeleteEntity(gun);
                entMan.DeleteEntity(human);
            });
            await server.WaitRunTicks(2);
        }

        Assert.That(failed, Is.Empty, "guns that spawn loaded but don't fire");

        await pair.CleanReturnAsync();
    }
}
