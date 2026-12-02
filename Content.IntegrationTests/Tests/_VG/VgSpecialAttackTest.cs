#nullable enable
using System.Collections.Generic;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Medical;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 kicks, bites, pistol whipping and point blank shots; the medical HUD's examine lines; the washing machine.
/// </summary>
[TestFixture]
public sealed class VgSpecialAttackTest
{
    private static float Brute(IEntityManager entMan, EntityUid uid)
    {
        return entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict
            .GetValueOrDefault(VgDamageTranslation.Brute).Float();
    }

    [Test]
    public async Task KicksAndBites()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var combat = entMan.System<VgCombatSystem>();

        EntityUid kicker = default;
        EntityUid victim = default;
        await server.WaitPost(() =>
        {
            kicker = entMan.SpawnEntity("MobHuman", map.GridCoords);
            victim = entMan.SpawnEntity("MobHuman", map.GridCoords);
            combat.SetIntent(kicker, VgIntent.Harm);
            combat.ToggleAttackType(kicker, VgAttackType.Kick);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgIntentComponent>(kicker).AttackType, Is.EqualTo(VgAttackType.Kick));
            combat.ToggleAttackType(kicker, VgAttackType.Kick);
            Assert.That(entMan.GetComponent<VgIntentComponent>(kicker).AttackType, Is.EqualTo(VgAttackType.Normal), "pressing it again turns it off");
            combat.ToggleAttackType(kicker, VgAttackType.Kick);
        });

        // A kick rolls 0-7; keep kicking until one lands.
        for (var i = 0; i < 30; i++)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(combat.TryUnarmed(kicker, victim), "kicked");
                Assert.That(combat.AttackDelayed(kicker), "kicks are slow");
            });
            await server.WaitRunTicks(1);
            if (Brute(entMan, victim) > 0)
                break;
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(Brute(entMan, victim), Is.GreaterThan(0), "a kick landed");

            // Biting: always 1-5, unless the mouth is covered.
            var before = Brute(entMan, victim);
            combat.ToggleAttackType(kicker, VgAttackType.Bite);
            Assert.That(combat.TryUnarmed(kicker, victim), "bit");
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(Brute(entMan, victim), Is.GreaterThan(0));

            var mask = entMan.SpawnEntity("ClothingMaskGas", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(kicker, mask, "mask", silent: true, force: true));
            Assert.That(combat.CanBite(kicker), Is.False, "a gas mask covers the mouth");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KickingAGrabbedVictimThrowsThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var combat = entMan.System<VgCombatSystem>();

        EntityUid kicker = default;
        EntityUid victim = default;
        await server.WaitPost(() =>
        {
            kicker = entMan.SpawnEntity("MobHuman", map.GridCoords);
            victim = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            var boots = entMan.SpawnEntity("ClothingShoesBootsJack", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(kicker, boots, "shoes", silent: true, force: true));
            Assert.That(entMan.System<Content.Shared._VG.Clothing.VgClothingSystem>().Get(boots)?.KickDamage, Is.EqualTo(3), "jackboots kick harder");
            combat.SetIntent(kicker, VgIntent.Grab);
            Assert.That(entMan.System<VgGrabSystem>().TryGrab(kicker, victim));
            combat.SetIntent(kicker, VgIntent.Harm);
            combat.ToggleAttackType(kicker, VgAttackType.Kick);
        });

        // Until a kick lands (a 0 misses), which lets go and throws them.
        for (var i = 0; i < 30 && entMan.HasComponent<VgGrabberComponent>(kicker); i++)
        {
            await server.WaitPost(() => combat.TryUnarmed(kicker, victim));
            await server.WaitRunTicks(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<VgGrabberComponent>(kicker), Is.False, "the grab is gone");
            Assert.That(entMan.HasComponent<Content.Shared.Throwing.ThrownItemComponent>(victim), "and they're flying");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PistolWhipAndPointBlank()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var combat = entMan.System<VgCombatSystem>();

        await server.WaitAssertion(() =>
        {
            var shooter = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var target = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var pistol = entMan.SpawnEntity("WeaponPistolMk58", map.GridCoords);
            var empty = entMan.SpawnEntity("WeaponPistolFlintlockEmpty", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<MeleeWeaponComponent>(pistol), "a gun is a club");
                Assert.That(combat.CanDischarge(pistol), "loaded");
                Assert.That(combat.CanDischarge(empty), Is.False, "empty");

                combat.SetIntent(shooter, VgIntent.Help);
                Assert.That(combat.ShootsPointBlank(shooter, pistol, target), Is.False, "help intent pistol whips");
                combat.SetIntent(shooter, VgIntent.Harm);
                Assert.That(combat.ShootsPointBlank(shooter, pistol, target), "harm intent shoots point blank");
                Assert.That(combat.ShootsPointBlank(shooter, empty, target), Is.False, "an empty gun pistol whips");
            });

            // vg13 point_blank: 30% more damage.
            var armor = entMan.System<VgArmorSystem>();
            var magnum = entMan.SpawnEntity("BulletMagnum", map.GridCoords);
            DamageSpecifier? damage = null;
            for (var i = 0; i < 50 && damage == null; i++)
            {
                damage = armor.AimShot(magnum, target, shooter, new DamageSpecifier());
            }

            Assert.That(damage, Is.Not.Null);
            Assert.That(damage!.DamageDict[VgDamageTranslation.Brute].Float(), Is.EqualTo(78).Within(0.05f), "a .357 point blank");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MedicalHudShowsRecords()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var examine = entMan.System<ExamineSystemShared>();

        EntityUid patient = default;
        EntityUid medic = default;
        await server.WaitPost(() =>
        {
            patient = entMan.SpawnEntity("MobHuman", map.GridCoords);
            medic = entMan.SpawnEntity("MobHuman", map.GridCoords);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(examine.GetExamineText(patient, medic).ToString(), Does.Not.Contain("Physical status"), "no HUD");

            var hud = entMan.SpawnEntity("ClothingEyesHudMedical", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(medic, hud, "eyes", silent: true, force: true));
            Assert.That(examine.GetExamineText(patient, medic).ToString(), Does.Contain("Physical status:").And.Contain("[None]"), "no record");

            var record = entMan.EnsureComponent<VgMedicalRecordComponent>(patient);
            entMan.System<VgMedicalRecordSystem>().SetStatus((patient, record), "Physically Unfit", "*Watch*");
            var text = examine.GetExamineText(patient, medic).ToString();
            Assert.That(text, Does.Contain("Medical Data").And.Contain("[Physically Unfit]").And.Contain("[*Watch*]"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WashingMachineCleansClothes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var interaction = entMan.System<SharedInteractionSystem>();
        var washing = entMan.System<VgWashingMachineSystem>();

        EntityUid user = default;
        EntityUid machine = default;
        EntityUid suit = default;
        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            machine = entMan.SpawnEntity("VgWashingMachine", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
            suit = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            entMan.EnsureComponent<VgBloodStainedComponent>(suit);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgWashingMachineComponent>(machine);
            var helmet = entMan.SpawnEntity("ClothingHeadHelmetBasic", map.GridCoords);
            interaction.InteractUsing(user, helmet, machine, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.State, Is.EqualTo(VgWashState.EmptyOpen), "a helmet does not fit");

            interaction.InteractUsing(user, suit, machine, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            Assert.That(comp.State, Is.EqualTo(VgWashState.FullOpen));
            Assert.That(washing.TryStart((machine, comp), null), Is.False, "the door is open");

            interaction.InteractHand(user, machine);
            Assert.That(comp.State, Is.EqualTo(VgWashState.FullClosed));
            Assert.That(washing.TryStart((machine, comp), null));
            Assert.That(comp.State, Is.EqualTo(VgWashState.Running));
        });

        await server.WaitRunTicks((int) (21 * server.Timing.TickRate));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgWashingMachineComponent>(machine);
            Assert.That(comp.State, Is.EqualTo(VgWashState.FullClosed), "done");
            Assert.That(entMan.HasComponent<VgBloodStainedComponent>(suit), Is.False, "washed");

            interaction.InteractHand(user, machine);
            Assert.That(comp.State, Is.EqualTo(VgWashState.EmptyOpen));
            Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(suit), Is.False, "taken out");

            // Again with a red crayon: the jumpsuit comes out red, and the crayon is used up.
            var crayon = entMan.SpawnEntity("CrayonRed", map.GridCoords);
            interaction.InteractUsing(user, suit, machine, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            interaction.InteractUsing(user, crayon, machine, map.GridCoords, checkCanInteract: false, checkCanUse: false);
            interaction.InteractHand(user, machine);
            Assert.That(washing.TryStart((machine, comp), null));
        });

        await server.WaitRunTicks((int) (21 * server.Timing.TickRate));

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var inside = containers.GetContainer(machine, VgWashingMachineComponent.ContainerId).ContainedEntities;
            Assert.That(inside, Has.Count.EqualTo(1));
            Assert.That(entMan.GetComponent<MetaDataComponent>(inside[0]).EntityPrototype?.ID, Is.EqualTo("ClothingUniformJumpsuitColorRed"), "dyed red");
            Assert.That(containers.GetContainer(machine, VgWashingMachineComponent.CrayonContainerId).ContainedEntities, Is.Empty, "crayon used up");
        });

        await pair.CleanReturnAsync();
    }
}
