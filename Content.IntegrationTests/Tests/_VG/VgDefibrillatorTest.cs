using System.Linq;
using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.PowerCell;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's defibrillator: what brings someone back and what doesn't, the emagged shock, and the wall recharger.
/// </summary>
[TestFixture]
[TestOf(typeof(VgDefibrillatorSystem))]
public sealed class VgDefibrillatorTest
{
    private static float Dmg(DamageableSystem damageable, EntityUid uid, string type)
    {
        return damageable.GetAllDamage(uid).DamageDict.TryGetValue(type, out var value) ? value.Float() : 0f;
    }

    [Test]
    public async Task RevivesOnlyWhatCanComeBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var defibs = entMan.System<VgDefibrillatorSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var mobState = entMan.System<MobStateSystem>();
            var defib = entMan.SpawnEntity("VgDefibrillator", map.GridCoords);
            var comp = entMan.GetComponent<VgDefibrillatorComponent>(defib);
            comp.Ready = true;
            var doctor = entMan.SpawnEntity("MobHuman", map.GridCoords);

            EntityUid Corpse(DamageSpecifier damage)
            {
                var body = entMan.SpawnEntity("MobHuman", map.GridCoords);
                damageable.TryChangeDamage(body, damage, true);
                Assert.That(mobState.IsDead(body));
                return body;
            }

            var oxygen = new DamageSpecifier();
            oxygen.DamageDict["Oxygen"] = 250;

            // Suffocated: the shock clears the oxygen damage and they come back, out cold.
            var suffocated = Corpse(oxygen);
            defibs.Defibrillate((defib, comp), doctor, suffocated);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(suffocated), Is.False);
                Assert.That(Dmg(damageable, suffocated, "Oxygen"), Is.Zero);
                Assert.That(entMan.System<VgStatusSystem>().IsParalysed(suffocated));
                Assert.That(comp.Charges, Is.EqualTo(9));
            });

            // Too broken to live once the oxygen damage is gone.
            var broken = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 120).WithVgZone(VgLimbs.Chest);
            broken.DamageDict["Toxin"] = 100;
            var wrecked = Corpse(broken);
            defibs.Defibrillate((defib, comp), doctor, wrecked);
            Assert.That(mobState.IsDead(wrecked));

            // No heart, no revival.
            var heartless = Corpse(oxygen);
            entMan.GetComponent<VgBodyComponent>(heartless).Organs.Remove(VgOrgans.Heart);
            defibs.Defibrillate((defib, comp), doctor, heartless);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(heartless));
                Assert.That(comp.Charges, Is.EqualTo(7));
            });

            // Emagged, on the living: a burn on the chest and a charge gone.
            comp.Emagged = true;
            var victim = entMan.SpawnEntity("MobHuman", map.GridCoords);
            defibs.ShockAttack((defib, comp), doctor, victim);
            Assert.Multiple(() =>
            {
                Assert.That(Dmg(damageable, victim, "Burn"), Is.GreaterThanOrEqualTo(30));
                Assert.That(comp.Charges, Is.EqualTo(6));
            });

            // vg13 M_HUSK and M_NOCLONE: a husk can't be brought back.
            comp.Emagged = false;
            var husk = Corpse(oxygen);
            entMan.GetComponent<VgBodyComponent>(husk).Husk = true;
            defibs.Defibrillate((defib, comp), doctor, husk);
            Assert.That(mobState.IsDead(husk), "irremediable genetic damage");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RechargerAddsCharges()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid defib = default;
        await server.WaitPost(() =>
        {
            var recharger = entMan.SpawnEntity("VgDefibRecharger", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(recharger, false);
            defib = entMan.SpawnEntity("VgDefibrillator", map.GridCoords);
            entMan.GetComponent<VgDefibrillatorComponent>(defib).Charges = 5;
            var containers = entMan.System<SharedContainerSystem>();
            Assert.That(containers.Insert(defib, containers.GetContainer(recharger, VgDefibRechargerComponent.ContainerId)));
        });

        await server.WaitRunTicks(pair.SecondsToTicks((3 * 60 + 10) / 30f));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgDefibrillatorComponent>(defib).Charges, Is.GreaterThanOrEqualTo(7));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ImprovisedAndAdvanced()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid advanced = default;
        await server.WaitAssertion(() =>
        {
            var defibs = entMan.System<VgDefibrillatorSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var mobState = entMan.System<MobStateSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            var doctor = entMan.SpawnEntity("MobHuman", map.GridCoords);

            EntityUid Corpse()
            {
                var body = entMan.SpawnEntity("MobHuman", map.GridCoords);
                var oxygen = new DamageSpecifier();
                oxygen.DamageDict["Oxygen"] = 250;
                damageable.TryChangeDamage(body, oxygen, true);
                Assert.That(mobState.IsDead(body));
                return body;
            }

            // vg13 trash.dm: a pie tin and five lengths of cable, then a second pie tin.
            var tin = entMan.SpawnEntity("VgTrashPietin", map.GridCoords);
            var cable = entMan.SpawnEntity("CableApcStack", map.GridCoords);
            hands.TryPickupAnyHand(doctor, cable);
            interaction.InteractUsing(doctor, cable, tin, map.GridCoords, checkCanInteract: false);
            var assembly = hands.EnumerateHeld(doctor).Single(h => h != cable && !entMan.IsQueuedForDeletion(h));
            Assert.That(entMan.GetComponent<MetaDataComponent>(assembly).EntityPrototype!.ID, Is.EqualTo("VgWiredPietinAssembly"));
            hands.TryDrop(doctor, cable);

            var tin2 = entMan.SpawnEntity("VgTrashPietin", map.GridCoords);
            hands.TryPickupAnyHand(doctor, tin2);
            interaction.InteractUsing(doctor, tin2, assembly, map.GridCoords, checkCanInteract: false);
            var impro = hands.EnumerateHeld(doctor).Single(h => !entMan.IsQueuedForDeletion(h));
            Assert.That(entMan.GetComponent<MetaDataComponent>(impro).EntityPrototype!.ID, Is.EqualTo("VgDefibrillatorImprovised"));
            var comp = entMan.GetComponent<VgDefibrillatorComponent>(impro);

            var cell = entMan.SpawnEntity("PowerCellHigh", map.GridCoords);
            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryInsert(impro, "cell_slot", cell, null));
            var battery = entMan.System<SharedBatterySystem>();
            var before = battery.GetCharge((cell, (Content.Shared.Power.Components.BatteryComponent?) null));

            // The shock brings them back; the cell pays, the holder gets a jolt and the patient a burn.
            var patient = Corpse();
            defibs.Defibrillate((impro, comp), doctor, patient);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(patient), Is.False);
                Assert.That(battery.GetCharge((cell, (Content.Shared.Power.Components.BatteryComponent?) null)), Is.EqualTo(before - 1800).Within(1));
                Assert.That(Dmg(damageable, doctor, "Burn"), Is.GreaterThan(0), "no insulated gloves");
                Assert.That(Dmg(damageable, patient, "Burn"), Is.EqualTo(5).Within(0.01f));
            });

            // vg13 /advanced: through an armor vest.
            advanced = entMan.SpawnEntity("VgDefibrillatorAdvanced", map.GridCoords);
            var adv = entMan.GetComponent<VgDefibrillatorComponent>(advanced);
            adv.Ready = true;
            var armored = Corpse();
            var vest = entMan.SpawnEntity("ClothingOuterArmorBasic", map.GridCoords);
            Assert.That(entMan.System<InventorySystem>().TryEquip(armored, vest, "outerClothing", true, true));
            defibs.Defibrillate((advanced, adv), doctor, armored);
            Assert.That(mobState.IsDead(armored), Is.False, "bluespace lightning skips the clothes");
            Assert.That(adv.Charges, Is.EqualTo(9));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(21));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgDefibrillatorComponent>(advanced).Charges, Is.EqualTo(10), "a charge back every 20 s");
        });

        await pair.CleanReturnAsync();
    }
}
