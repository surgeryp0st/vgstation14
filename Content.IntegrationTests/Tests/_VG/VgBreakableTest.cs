using System.Linq;
using System.Numerics;
using Content.Server._VG.Objects;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Objects;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 breakable.dm: armor and resistance, breaking into fragments, items on harm intent, kicking items around.
/// </summary>
[TestFixture]
[TestOf(typeof(VgBreakableSystem))]
public sealed class VgBreakableTest
{
    [Test]
    public async Task ObjectsBreak()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._VG.CCVar.VgCCVars.TileThrows, true));
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var breakable = entMan.System<VgBreakableSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var combat = entMan.System<VgCombatSystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        EntityUid user = default, beaker = default, spared = default, struck = default, flashlight = default, kicked = default;
        EntityUid burnt = default;

        EntityCoordinates At(int x, int y) => new(map.Grid, x + 0.5f, y + 0.5f);
        int Count(string proto) => entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == proto);

        await server.WaitAssertion(() =>
        {
            var plating = new Tile(tileDefs["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 16; x++)
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(map.Grid);
            gravity.Inherent = true;
            gravity.Enabled = true;

            // modify_incoming_damage(): at or under the armor glances off; over it, the resistance comes off.
            flashlight = entMan.SpawnEntity("FlashlightLantern", At(5, 3));
            var flash = entMan.GetComponent<VgBreakableComponent>(flashlight);
            Assert.That(flash.Health, Is.EqualTo(30f), "breakable_init()");
            Assert.That(VgBreakableSystem.ModifyIncomingDamage(flash, 10, "melee"), Is.Zero);
            Assert.That(VgBreakableSystem.ModifyIncomingDamage(flash, 15, "melee"), Is.EqualTo(5f));
            Assert.That(breakable.TakeDamage((flashlight, flash), 15), Is.EqualTo(5f));
            Assert.That(flash.Health, Is.EqualTo(25f));

            // A beaker: 3 health behind 2 of armor.
            beaker = entMan.SpawnEntity("Beaker", At(1, 3));
            var comp = entMan.GetComponent<VgBreakableComponent>(beaker);
            Assert.That(breakable.TakeDamage((beaker, comp), 2), Is.Zero, "glances off");
            Assert.That(breakable.TakeDamage((beaker, comp), 5), Is.EqualTo(5f));

            // SS14's Destructible (5 damage for a beaker) is off it.
            burnt = entMan.SpawnEntity("Beaker", At(3, 3));
            var damage = new DamageSpecifier();
            damage.DamageDict["Brute"] = 100;
            entMan.System<DamageableSystem>().TryChangeDamage(burnt, damage);

            // An item on harm intent hits it; on help intent it doesn't.
            user = entMan.SpawnEntity("MobHuman", At(1, 1));
            var crowbar = entMan.SpawnEntity("Crowbar", At(1, 1));
            Assert.That(hands.TryPickupAnyHand(user, crowbar));
            spared = entMan.SpawnEntity("Beaker", At(2, 1));
            struck = entMan.SpawnEntity("Beaker", At(1, 2));
            interaction.InteractUsing(user, crowbar, spared, At(2, 1));
            combat.SetIntent(user, VgIntent.Harm);
            interaction.InteractUsing(user, crowbar, struck, At(1, 2));
            // The flashlight's armor of 10 turns a crowbar.
            interaction.InteractUsing(user, crowbar, flashlight, At(5, 3));
            Assert.That(flash.Health, Is.EqualTo(25f));

            // vg13 /obj/item/kick_act(): kicked east, get_kick_power() tiles.
            kicked = entMan.SpawnEntity("Wrench", At(2, 0));
            var kicker = entMan.SpawnEntity("MobHuman", At(1, 0));
            var kick = new VgKickObjectEvent(kicker);
            entMan.EventBus.RaiseLocalEvent(kicked, ref kick);
            Assert.That(kick.Handled);
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(beaker), "out of health, it breaks");
                Assert.That(entMan.Deleted(struck), "a crowbar on harm intent breaks a beaker");
                Assert.That(Count("ShardGlass"), Is.EqualTo(2), "each leaves a shard");
                Assert.That(entMan.Deleted(spared), Is.False, "not on help intent");
                Assert.That(entMan.Deleted(burnt), Is.False, "SS14's Destructible doesn't break vg13's breakables");
                Assert.That(entMan.Deleted(flashlight), Is.False);
                var x = entMan.GetComponent<TransformComponent>(kicked).LocalPosition.X;
                Assert.That(x, Is.GreaterThan(5f), "a kicked item flies");
            });
        });

        await pair.CleanReturnAsync();
    }
}
