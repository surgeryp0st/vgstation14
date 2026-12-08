using Content.Shared._VG.Combat;
using Content.Shared._VG.Status;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 check_shields(): held shields block with prob(50 - damage / 3), unless their holder is incapacitated.
/// </summary>
[TestFixture]
[TestOf(typeof(VgShieldSystem))]
public sealed class VgShieldTest
{
    [Test]
    public async Task ShieldsBlock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var shields = entMan.System<VgShieldSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var toggle = entMan.System<ItemToggleSystem>();

        int Blocks(EntityUid mob, float damage, EntityUid with, int tries = 400)
        {
            var n = 0;
            for (var i = 0; i < tries; i++)
            {
                if (shields.CheckShields(mob, damage, with))
                    n++;
            }

            return n;
        }

        await server.WaitAssertion(() =>
        {
            var attacker = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var crowbar = entMan.SpawnEntity("Crowbar", map.GridCoords);

            // SS14's ids give vg13's shields.
            var riotHolder = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var riot = entMan.SpawnEntity("RiotShield", map.GridCoords);
            Assert.That(entMan.HasComponent<VgShieldComponent>(riot));
            Assert.That(Blocks(riotHolder, 0, crowbar), Is.Zero, "no shield, no block");
            Assert.That(hands.TryPickupAnyHand(riotHolder, riot));

            // prob(50) at no damage, prob(50 - 30) at 90, never from 150 up.
            Assert.That(Blocks(riotHolder, 0, crowbar), Is.InRange(140, 260));
            Assert.That(Blocks(riotHolder, 90, crowbar), Is.InRange(40, 125));
            Assert.That(Blocks(riotHolder, 150, crowbar), Is.Zero);
            Assert.That(Blocks(riotHolder, 0, attacker), Is.InRange(140, 260), "hands are blocked like anything else");

            // vg13 incapacitated(): nothing is blocked lying stunned.
            entMan.System<VgStatusSystem>().Paralyse(riotHolder, 100);
            Assert.That(Blocks(riotHolder, 0, crowbar), Is.Zero);

            // The energy shield is one only while it's on: force 3 and tiny, then force 10 and large.
            var energyHolder = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var energy = entMan.SpawnEntity("EnergyShield", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(energy).EntityName, Is.EqualTo("energy combat shield"));
            Assert.That(hands.TryPickupAnyHand(energyHolder, energy));
            Assert.That(Blocks(energyHolder, 0, crowbar), Is.Zero, "off");
            Assert.That(entMan.GetComponent<ItemComponent>(energy).Size.Id, Is.EqualTo("Tiny"));
            Assert.That(toggle.TryActivate(energy, energyHolder));
            Assert.That(Blocks(energyHolder, 0, crowbar), Is.InRange(140, 260), "on");
            Assert.That(entMan.GetComponent<ItemComponent>(energy).Size.Id, Is.EqualTo("Large"));
            Assert.That(entMan.GetComponent<MeleeWeaponComponent>(energy).Damage.GetTotal().Float(), Is.EqualTo(10f));
            Assert.That(toggle.TryDeactivate(energy, energyHolder));
            Assert.That(Blocks(energyHolder, 0, crowbar), Is.Zero, "off again");

            // vg13's buckler blocks nothing (its on_block() never calls the parent's) and is knocked out of the hand.
            var bucklerHolder = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var buckler = entMan.SpawnEntity("WoodenBuckler", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(bucklerHolder, buckler));
            Assert.That(Blocks(bucklerHolder, 5, crowbar), Is.Zero);
            Assert.That(hands.IsHolding(bucklerHolder, buckler), "light hits leave it be");
            Assert.That(Blocks(bucklerHolder, 30, crowbar), Is.Zero);
            Assert.That(hands.IsHolding(bucklerHolder, buckler), Is.False, "a heavy hit breaks it apart");
        });

        await pair.CleanReturnAsync();
    }
}
