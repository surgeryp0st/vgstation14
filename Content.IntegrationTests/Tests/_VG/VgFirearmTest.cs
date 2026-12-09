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
    ///     The guns worked by hand: the Righteous Bison is pumped up from flat, the energy shotgun is pumped before
    ///     each shot, the Russian revolver holds one round and spins, the Roulette Revolver fires what it picks, and
    ///     the gatling laser fires a burst.
    /// </summary>
    [Test]
    public async Task HandWorkedGuns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var battery = entMan.System<Content.Shared.Power.EntitySystems.SharedBatterySystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        EntityUid human = default, gun = default;

        async Task Take(string id)
        {
            await server.WaitAssertion(() =>
            {
                if (gun.IsValid())
                    entMan.DeleteEntity(gun);
                if (!human.IsValid())
                    human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                gun = entMan.SpawnEntity(id, map.GridCoords);
                Assert.That(hands.TryPickupAnyHand(human, gun), $"{id}: picked up");
            });
            await server.WaitRunTicks(40);
        }

        // Bison: flat, 200 a pull, five pulls to full.
        await Take("VgGunBison");
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(0), "the Bison starts flat");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(battery.GetCharge(gun).Charge, Is.EqualTo(200).Within(0.01), "one pull");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(2));
        });
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() => Assert.That(Shoot(entMan, human, gun), "a pumped Bison fires"));
        await server.WaitRunTicks(40);

        // Energy shotgun: pumped before each shot, mode by alt-click rather than use in hand.
        await Take("VgGunEnergyShotgun");
        await server.WaitAssertion(() =>
        {
            Assert.That(Shoot(entMan, human, gun), Is.False, "not pumped");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).Pumped, "pumped");
            Assert.That(entMan.GetComponent<BatteryAmmoProviderComponent>(gun).Prototype, Is.EqualTo("VgProjectileEnergyElectrodeFast"),
                "use in hand leaves the mode alone");
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(Shoot(entMan, human, gun), "pumped: it fires");
            Assert.That(entMan.GetComponent<VgFirearmComponent>(gun).Pumped, Is.False);
            interaction.AltInteract(human, gun);
            Assert.That(entMan.GetComponent<BatteryAmmoProviderComponent>(gun).Prototype, Is.EqualTo("VgProjectileEnergyElectrodeScatter"),
                "alt-click switches to SWEEPER");
        });
        await server.WaitRunTicks(40);

        // Russian revolver: one round in six, and use in hand spins rather than empties.
        await Take("VgGunRussianRevolver");
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(1));
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Rounds(entMan, gun), Is.EqualTo(1), "spun, not emptied");
        });

        // Roulette Revolver: the shot is picked from its list.
        await Take("VgGunRouletteRevolver");
        await server.WaitAssertion(() =>
        {
            var firearm = entMan.GetComponent<VgFirearmComponent>(gun);
            Assert.That(firearm.Roulette, Has.Count.GreaterThan(20));
            firearm.Roulette.Clear();
            firearm.Roulette.Add("VgProjectileBulletPellet");
            Assert.That(Shoot(entMan, human, gun), "the Roulette Revolver fires");
            Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(gun).Proto.Id, Is.EqualTo("VgProjectileBulletPellet"));
            Assert.That(Rounds(entMan, gun), Is.EqualTo(5));
        });
        await server.WaitRunTicks(40);

        // Gatling laser: one pull, ten beams.
        await Take("VgGunGatlingLaser");
        var before = 0;
        await server.WaitAssertion(() =>
        {
            before = Rounds(entMan, gun);
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Shoot(entMan, human, gun), "the gatling laser fires");
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(before - Rounds(entMan, gun), Is.EqualTo(10), "ten beams' charge");
            entMan.DeleteEntity(gun);
            entMan.DeleteEntity(human);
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
            // The Roulette Revolver may fire a rocket that takes the test's floor with it, and the Russian revolver
            // only fires one pull in six.
            .Where(p => !p.Abstract && p.Components.ContainsKey("VgFirearm") && p.ID != "VgGunRouletteRevolver" &&
                        p.ID != "VgGunRussianRevolver")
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
                // Pumped, or wielded, first.
                if (entMan.GetComponent<VgFirearmComponent>(gun).Pump || entMan.HasComponent<Content.Shared._VG.Wield.VgWieldComponent>(gun))
                    entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            });
            await server.WaitRunTicks(40);
            await server.WaitAssertion(() =>
            {
                // The hunting rifle is wielded, then pumped.
                if (entMan.GetComponent<VgFirearmComponent>(gun) is { Pump: true, Pumped: false })
                    entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);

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

    /// <summary>
    ///     vg13's two-handed guns: the gatling guns and the Hecate only fire wielded, wielding needs the other hand
    ///     empty, weighs their holder down and (the Hecate) doubles the view; the gatling gun fires four rounds a pull
    ///     and throws a casing out for each; the gatling laser's cell comes out and it doesn't fit a recharger.
    /// </summary>
    [Test]
    public async Task WieldedGuns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var movement = entMan.System<Content.Shared._VG.Movement.VgMovementSystem>();
        EntityUid human = default, gun = default, other = default;

        bool Wielded() => entMan.GetComponent<Content.Shared.Wieldable.Components.WieldableComponent>(gun).Wielded;
        float Multiplier() => movement.TallyMultiplier((human, entMan.GetComponent<Content.Shared._VG.Body.VgBodyComponent>(human)));

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunGatling", map.GridCoords);
            other = entMan.SpawnEntity("VgGunGlock", map.GridCoords);
        });
        await server.WaitRunTicks(5);
        float bare = 0;
        await server.WaitAssertion(() =>
        {
            bare = Multiplier();
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
            Assert.That(hands.TryPickupAnyHand(human, other), "other hand full");
            Assert.That(Multiplier(), Is.EqualTo(bare * 1.4f).Within(0.001), "carried: MINIGUN_SLOWDOWN_NONWIELDED");
            Assert.That(State(entMan, gun), Is.EqualTo("minigun100"));

            interaction.UseInHandInteraction(human, gun);
            Assert.That(Wielded(), Is.False, "no empty hand: not wielded, and nothing dropped");
            Assert.That(hands.IsHolding(human, other), "the other hand keeps what it holds");
            Assert.That(Shoot(entMan, human, gun), Is.False, "unwielded: no shot");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(200));
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(hands.TryDrop(human, other), "dropped the pistol");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Wielded(), "wielded by use in hand");
            Assert.That(Multiplier(), Is.EqualTo(bare * 8f).Within(0.001), "MINIGUN_SLOWDOWN_WIELDED");
            Assert.That(entMan.GetComponent<Content.Shared.Item.ItemComponent>(gun).HeldPrefix, Is.EqualTo("minigun1"));
            Assert.That(Shoot(entMan, human, gun), "wielded: it fires");
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(196), "four rounds a pull");
            Assert.That(State(entMan, gun), Is.EqualTo("minigun100"), "196 of 200 rounds up to 100");
            var casings = 0;
            var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "VgCasingGatling")
                    casings++;
            }

            Assert.That(casings, Is.EqualTo(4), "a casing for each");

            interaction.UseInHandInteraction(human, gun);
            Assert.That(Wielded(), Is.False, "use in hand lets go again");
            Assert.That(Multiplier(), Is.EqualTo(bare * 1.4f).Within(0.001));
            entMan.DeleteEntity(gun);

            // The Hecate: twice the view while wielded.
            gun = entMan.SpawnEntity("VgGunHecate", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            var eye = entMan.EnsureComponent<Content.Shared.Movement.Components.ContentEyeComponent>(human);
            Assert.That(Multiplier(), Is.EqualTo(bare * 2f).Within(0.001));
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Wielded());
            Assert.That(eye.TargetZoom.X, Is.EqualTo(2f).Within(0.001), "scope");
            Assert.That(Multiplier(), Is.EqualTo(bare * 10f).Within(0.001));
            Assert.That(hands.TryDrop(human, gun), "dropped");
            Assert.That(Wielded(), Is.False);
            Assert.That(eye.TargetZoom.X, Is.EqualTo(1f).Within(0.001), "view back");
            entMan.DeleteEntity(gun);

            // The gatling laser: its cell comes out, and it won't go in a recharger.
            gun = entMan.SpawnEntity("VgGunGatlingLaser", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(human, gun), "picked up");
        });
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(100), "a high-capacity cell: 100 beams");
            interaction.UseInHandInteraction(human, gun);
            Assert.That(Wielded());
            Assert.That(Shoot(entMan, human, gun), "it fires");
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(Rounds(entMan, gun), Is.EqualTo(90), "ten beams a pull");
            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryGetSlot(gun, "cell_slot", out var slot));
            var verbs = entMan.System<Content.Shared.Verbs.SharedVerbSystem>().GetLocalVerbs(gun, human, typeof(Content.Shared.Verbs.Verb));
            var detach = verbs.FirstOrDefault(v => v.Text == "Detach cell");
            Assert.That(detach, Is.Not.Null, "Detach cell verb");
            detach!.Act!.Invoke();
            Assert.That(slot!.HasItem, Is.False, "the cell is out");
            Assert.That(Rounds(entMan, gun), Is.EqualTo(0));

            var charger = entMan.SpawnEntity("WeaponCapacitorRecharger", map.GridCoords);
            Assert.That(slots.TryGetSlot(charger, "charger_slot", out var chargerSlot));
            Assert.That(slots.CanInsert(charger, chargerSlot!, gun, human), Is.False, "too huge for a recharger");
            var laser = entMan.SpawnEntity("VgGunLaser", map.GridCoords);
            Assert.That(slots.CanInsert(charger, chargerSlot!, laser, human), "a laser gun fits");
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    ///     The wielded Hecate is drawn from vg13's 64x64 in-hand sheet on every client.
    /// </summary>
    [Test]
    public async Task WieldedHecateSprite()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default, gun = default;

        await server.WaitAssertion(() =>
        {
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            gun = entMan.SpawnEntity("VgGunHecate", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(human, gun), "picked up");
            entMan.System<SharedInteractionSystem>().UseInHandInteraction(human, gun);
            Assert.That(entMan.GetComponent<Content.Shared.Wieldable.Components.WieldableComponent>(gun).Wielded);
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var clientEnt = pair.Client.EntMan;
            var uid = pair.ToClientUid(human);
            var sprites = clientEnt.System<Robust.Client.GameObjects.SpriteSystem>();
            var sprite = clientEnt.GetComponent<Robust.Client.GameObjects.SpriteComponent>(uid);
            var found = false;
            foreach (var side in new[] { "left", "right" })
            {
                if (!sprites.LayerMapTryGet((uid, sprite), $"hecate-wielded-inhand-{side}", out var layer, false))
                    continue;
                found = true;
                Assert.That(sprite[layer].Visible);
                Assert.That(((Robust.Client.GameObjects.SpriteComponent.Layer) sprite[layer]).ActualRsi?.Path.ToString(),
                    Does.EndWith("guns64.rsi"));
            }

            Assert.That(found, "a wielded in-hand layer");
        });

        await pair.CleanReturnAsync();
    }
}
