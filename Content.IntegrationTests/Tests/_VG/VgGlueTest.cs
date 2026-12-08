using Content.Shared._VG.Buckle;
using Content.Shared._VG.Glue;
using Content.Shared._VG.Movement;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 glue: glued items stay in the hand, glued clothing stays on, nobody leaves a glued chair; school glue
///     wears off and washes off.
/// </summary>
[TestFixture]
[TestOf(typeof(VgGlueSystem))]
public sealed class VgGlueTest
{
    [Test]
    public async Task GlueSticks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var glue = entMan.System<VgGlueSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var inventory = entMan.System<InventorySystem>();
        var interaction = entMan.System<SharedInteractionSystem>();
        EntityUid user = default, crowbar = default, wrench = default, washed = default, sitter = default, chair = default;

        EntityCoordinates At(int x, int y) => new(map.Grid, x + 0.5f, y + 0.5f);

        await server.WaitAssertion(() =>
        {
            var plating = new Tile(tileDefs["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 8; x++)
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, y), plating);
            }

            user = entMan.SpawnEntity("MobHuman", At(1, 1));

            // The superglue bottle: one use, on items and beds only.
            var bottle = entMan.SpawnEntity("VgGlue", At(1, 1));
            Assert.That(hands.TryPickupAnyHand(user, bottle));
            var wall = entMan.SpawnEntity("WallSolid", At(1, 2));
            interaction.InteractUsing(user, bottle, wall, At(1, 2));
            Assert.That(entMan.GetComponent<VgGlueBottleComponent>(bottle).Uses, Is.EqualTo(1), "a waste of glue");
            crowbar = entMan.SpawnEntity("Crowbar", At(2, 1));
            interaction.InteractUsing(user, bottle, crowbar, At(2, 1));
            Assert.That(entMan.GetComponent<VgGlueBottleComponent>(bottle).Uses, Is.Zero);
            Assert.That(glue.State(crowbar), Is.EqualTo(VgGlueState.Perma));
            wrench = entMan.SpawnEntity("Wrench", At(2, 1));
            interaction.InteractUsing(user, bottle, wrench, At(2, 1));
            Assert.That(glue.State(wrench), Is.EqualTo(VgGlueState.None), "the bottle is empty");
            Assert.That(hands.TryDrop(user, bottle));

            // It's stuck to your hands.
            Assert.That(hands.TryPickupAnyHand(user, crowbar));
            Assert.That(hands.TryDrop(user, crowbar), Is.False, "a glued item can't be dropped");
            Assert.That(glue.StuckThrow(user, crowbar), "or thrown");
            Assert.That(hands.IsHolding(user, crowbar));

            // School glue: four uses, and it wears off.
            var school = entMan.SpawnEntity("DrinkSpaceGlue", At(1, 1));
            Assert.That(entMan.GetComponent<MetaDataComponent>(school).EntityName, Is.EqualTo("bottle of school glue"));
            Assert.That(entMan.GetComponent<VgGlueBottleComponent>(school).Uses, Is.EqualTo(4));
            glue.GlueAct(wrench, TimeSpan.FromSeconds(0.5), VgGlueState.Temp);
            Assert.That(glue.State(wrench), Is.EqualTo(VgGlueState.Temp));

            // Water washes temporary glue off, not superglue.
            washed = entMan.SpawnEntity("Screwdriver", At(5, 3));
            glue.GlueAct(washed, TimeSpan.FromMinutes(3), VgGlueState.Temp);
            var stays = entMan.SpawnEntity("Screwdriver", At(5, 3));
            glue.GlueAct(stays, TimeSpan.Zero, VgGlueState.Perma);
            glue.CleanTile(map.Grid, new Vector2i(5, 3));
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.None));
            Assert.That(glue.State(stays), Is.EqualTo(VgGlueState.Perma));

            // Glued clothing can't be taken off, though it can be dropped from a hand.
            Assert.That(inventory.TryGetSlotEntity(user, "shoes", out var shoes) || inventory.TryGetSlotEntity(user, "jumpsuit", out shoes),
                Is.False, "a bare test human");
            var worn = entMan.SpawnEntity("ClothingShoesColorBlack", At(1, 1));
            Assert.That(inventory.TryEquip(user, worn, "shoes", silent: true, force: true));
            glue.GlueAct(worn, TimeSpan.Zero, VgGlueState.Perma);
            Assert.That(inventory.TryUnequip(user, "shoes", silent: true), Is.False, "glued shoes stay on");
            var loose = entMan.SpawnEntity("ClothingShoesColorBlack", At(1, 1));
            glue.GlueAct(loose, TimeSpan.Zero, VgGlueState.Perma);
            var other = entMan.SpawnEntity("MobHuman", At(3, 3));
            Assert.That(hands.TryPickupAnyHand(other, loose));
            Assert.That(hands.TryDrop(other, loose), "glued clothing isn't stuck to the hand");

            // Nobody comes off a glued chair.
            chair = entMan.SpawnEntity("Chair", At(6, 1));
            sitter = entMan.SpawnEntity("MobHuman", At(6, 1));
            Assert.That(entMan.System<SharedBuckleSystem>().TryBuckle(sitter, sitter, chair));
            glue.GlueAct(chair, TimeSpan.Zero, VgGlueState.Perma);
            Assert.That(entMan.System<VgBuckleSystem>().ManualUnbuckle((chair, entMan.GetComponent<StrapComponent>(chair)), sitter),
                Is.False);
            Assert.That(entMan.GetComponent<BuckleComponent>(sitter).BuckledTo, Is.EqualTo(chair));

            // Glue on the floor: vg13 slowdown_modifier 4.
            var tile = entMan.System<VgTileMovementSystem>();
            Assert.That(tile.TurfSlowdown(other), Is.EqualTo(1f));
            entMan.SpawnEntity("VgGlueDecal", At(3, 3));
            Assert.That(tile.TurfSlowdown(other), Is.EqualTo(4f));
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(glue.State(wrench), Is.EqualTo(VgGlueState.None), "temporary glue wears off");
            Assert.That(glue.State(crowbar), Is.EqualTo(VgGlueState.Perma));
            Assert.That(hands.IsHolding(user, crowbar));
        });

        await pair.CleanReturnAsync();
    }
}
