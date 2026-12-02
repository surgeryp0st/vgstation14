#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._VG.Combat;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     Every melee weapon, held by a vg13 human on harm intent, hits a mob it's clicked on (vg13 attackby()), through the
///     whole click pipeline. Weapons that switch on (energy swords) are switched on, two-handed ones wielded.
/// </summary>
[TestFixture]
public sealed class VgMeleeWeaponsTest
{
    [Test]
    public async Task EveryMeleeWeaponHits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var failures = new List<string>();
        var tested = 0;

        // Air, so barotrauma doesn't count as a hit.
        await server.WaitPost(() =>
        {
            var air = new Content.Shared.Atmos.GasMixture(Content.Shared.Atmos.Atmospherics.CellVolume) { Temperature = Content.Shared.Atmos.Atmospherics.T20C };
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, 82.10312f);
            entMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });

        var weapons = protoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && !p.HideSpawnMenu && p.Components.ContainsKey("MeleeWeapon") &&
                        p.Components.ContainsKey("Item") && !p.Components.ContainsKey("MobState") &&
                        !p.Components.ContainsKey("Gun") && !p.ID.StartsWith("ClothingHands") &&
                        p.ID != "Gohei") // holy damage, which only hurts the unholy
            .Select(p => p.ID)
            .OrderBy(id => id)
            .ToList();

        foreach (var id in weapons)
        {
            EntityUid user = default, target = default, weapon = default;
            var picked = false;
            await server.WaitPost(() =>
            {
                user = entMan.SpawnEntity("MobHuman", map.GridCoords);
                target = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
                weapon = entMan.SpawnEntity(id, map.GridCoords);
                tested++;
                picked = entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, weapon, checkActionBlocker: false);
                if (!picked)
                    return;

                if (entMan.HasComponent<ItemToggleComponent>(weapon))
                    entMan.System<ItemToggleSystem>().TryActivate(weapon, user: null, predicted: false);
                if (entMan.TryGetComponent<WieldableComponent>(weapon, out var wieldable))
                    entMan.System<SharedWieldableSystem>().TryWield((weapon, wieldable), user);
                entMan.System<VgCombatSystem>().SetIntent(user, VgIntent.Harm);
            });

            if (!picked)
            {
                await server.WaitPost(() =>
                {
                    entMan.DeleteEntity(user);
                    entMan.DeleteEntity(target);
                    entMan.DeleteEntity(weapon);
                });
                continue; // too big to hold (microwaves and the like)
            }

            // Things that do no damage (beakers, horns, books) do nothing to a mob, as vg13's forceless items.
            var harmless = false;
            await server.WaitPost(() =>
            {
                var melee = entMan.GetComponent<MeleeWeaponComponent>(weapon);
                harmless = entMan.System<SharedMeleeWeaponSystem>().GetDamage(weapon, user, melee).GetTotal() <= 0;
            });
            if (harmless)
            {
                tested--;
                await server.WaitPost(() =>
                {
                    entMan.DeleteEntity(user);
                    entMan.DeleteEntity(target);
                    entMan.DeleteEntity(weapon);
                });
                continue;
            }

            // Clicks a tick apart: vg13 rolls (misses) are seeded from the tick.
            var hit = false;
            for (var i = 0; i < 8 && !hit; i++)
            {
                await server.WaitPost(() =>
                {
                    var damageable = entMan.System<DamageableSystem>();
                    var before = damageable.GetTotalDamage(target);
                    entMan.System<VgCombatSystem>().DelayNextAttack(user, TimeSpan.Zero);
                    entMan.System<SharedInteractionSystem>().UserInteraction(user, entMan.GetComponent<TransformComponent>(target).Coordinates, target);
                    hit = damageable.GetTotalDamage(target) > before;
                });
                await server.WaitRunTicks(1);
            }

            if (!hit)
            {
                var reason = "";
                await server.WaitPost(() =>
                {
                    var melee = entMan.GetComponent<MeleeWeaponComponent>(weapon);
                    var damage = entMan.System<SharedMeleeWeaponSystem>().GetDamage(weapon, user, melee).GetTotal();
                    entMan.System<VgCombatSystem>().DelayNextAttack(user, TimeSpan.Zero);
                    var handled = entMan.System<SharedInteractionSystem>().InteractUsing(user, weapon, target,
                        entMan.GetComponent<TransformComponent>(target).Coordinates, checkCanInteract: false, checkCanUse: false);
                    var held = entMan.System<SharedHandsSystem>().IsHolding(user, weapon);
                    reason = damage <= 0 ? "zero damage" : handled ? "click taken by another interaction" : !held ? "not held" : "unknown";
                });
                failures.Add($"{id}: {reason}");
            }

            await server.WaitPost(() =>
            {
                entMan.DeleteEntity(user);
                entMan.DeleteEntity(target);
                entMan.DeleteEntity(weapon);
            });
        }

        TestContext.Out.WriteLine($"{tested} weapons, {failures.Count} failing:\n" + string.Join("\n", failures));
        Assert.That(failures, Is.Empty, $"{failures.Count} of {tested} weapons don't hit:\n" + string.Join("\n", failures));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 do_attack_animation(): a hit makes the server send the attack, and the client draws the weapon's ghost on
    ///     the target (vg13's default "item" animation).
    /// </summary>
    [Test]
    public async Task HitsDrawTheItemAnimation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid user = default, target = default;
        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            target = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new System.Numerics.Vector2(1, 0)));
            var bat = entMan.SpawnEntity("BaseBallBat", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, bat, checkActionBlocker: false));
            entMan.System<VgCombatSystem>().SetIntent(user, VgIntent.Harm);
        });
        await pair.RunTicksSync(5);

        int Ghosts() => client.EntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "WeaponArcStatic");
        var before = 0;
        await client.WaitPost(() => before = Ghosts());

        await server.WaitPost(() =>
            entMan.System<SharedInteractionSystem>().UserInteraction(user, entMan.GetComponent<TransformComponent>(target).Coordinates, target));
        await pair.RunTicksSync(3);

        await client.WaitAssertion(() => Assert.That(Ghosts(), Is.GreaterThan(before), "the bat's ghost on the target"));

        await pair.CleanReturnAsync();
    }
}
