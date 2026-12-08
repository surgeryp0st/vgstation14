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

            var other0 = entMan.SpawnEntity("MobHuman", At(7, 4));

            // Water washes temporary glue off, not superglue.
            washed = entMan.SpawnEntity("Screwdriver", At(5, 3));
            glue.GlueAct(washed, TimeSpan.FromMinutes(3), VgGlueState.Temp);
            var stays = entMan.SpawnEntity("Screwdriver", At(5, 3));
            glue.GlueAct(stays, TimeSpan.Zero, VgGlueState.Perma);
            var reactive = entMan.System<Content.Shared.Chemistry.ReactiveSystem>();
            var water = new Content.Shared.Chemistry.Reagent.ReagentQuantity("Water", 5);
            var glueReagent = new Content.Shared.Chemistry.Reagent.ReagentQuantity("SpaceGlue", 5);
            glue.CleanTile(map.Grid, new Vector2i(5, 3));
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.Temp), "water on the floor only takes the floor's glue");
            reactive.ReactionEntity(washed, Content.Shared.Chemistry.ReactionMethod.Touch, water);
            reactive.ReactionEntity(stays, Content.Shared.Chemistry.ReactionMethod.Touch, water);
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.None));
            Assert.That(glue.State(stays), Is.EqualTo(VgGlueState.Perma));

            // The reagent glues any item, Reactive or not; bleach on the floor cleans what lies there; a spray
            // reaches what lies on the tiles it crosses; soap cleans it.
            Assert.That(entMan.HasComponent<Content.Shared.Chemistry.Reaction.ReactiveComponent>(washed), Is.False);
            reactive.ReactionEntity(washed, Content.Shared.Chemistry.ReactionMethod.Touch, glueReagent);
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.Temp));
            glue.CleanTile(map.Grid, new Vector2i(5, 3), true);
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.None));
            var puff = new Content.Shared.Chemistry.Components.Solution("SpaceGlue", 5);
            glue.VaporTile(map.Grid, new Vector2i(5, 3), puff);
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.Temp));
            glue.VaporTile(map.Grid, new Vector2i(5, 3), new Content.Shared.Chemistry.Components.Solution("SpaceCleaner", 5));
            Assert.That(glue.State(washed), Is.EqualTo(VgGlueState.None));
            Assert.That(glue.State(stays), Is.EqualTo(VgGlueState.Perma));

            // vg13's types: a belt, a pack and a headset aren't clothing (they stick to the hand); shoes are.
            foreach (var (id, clothing) in new[]
                     {
                         ("ClothingBeltUtility", false), ("ClothingBackpack", false), ("ClothingHeadsetGrey", false),
                         ("ClothingShoesColorBlack", true), ("ClothingHeadHelmetBasic", true),
                     })
            {
                var thing = entMan.SpawnEntity(id, At(5, 5));
                Assert.That(glue.IsClothing(thing), Is.EqualTo(clothing), id);
                entMan.DeleteEntity(thing);
            }

            // Glue splashed on someone: what they hold, and the clothes they wear. Water on them takes it off again.
            var splashed = entMan.SpawnEntity("MobHuman", At(7, 5));
            var heldItem = entMan.SpawnEntity("Wrench", At(7, 5));
            var belt = entMan.SpawnEntity("ClothingBeltUtility", At(7, 5));
            var hat = entMan.SpawnEntity("ClothingHeadHelmetBasic", At(7, 5));
            Assert.That(hands.TryPickupAnyHand(splashed, heldItem));
            Assert.That(inventory.TryEquip(splashed, belt, "belt", silent: true, force: true));
            Assert.That(inventory.TryEquip(splashed, hat, "head", silent: true, force: true));
            reactive.ReactionEntity(splashed, Content.Shared.Chemistry.ReactionMethod.Touch, glueReagent);
            Assert.That(glue.State(heldItem), Is.EqualTo(VgGlueState.Temp));
            Assert.That(glue.State(hat), Is.EqualTo(VgGlueState.Temp));
            Assert.That(glue.State(belt), Is.EqualTo(VgGlueState.None), "a belt isn't clothing in vg13");
            Assert.That(inventory.TryUnequip(splashed, "head", silent: true), Is.False);
            reactive.ReactionEntity(splashed, Content.Shared.Chemistry.ReactionMethod.Touch, water);
            Assert.That(glue.State(heldItem), Is.EqualTo(VgGlueState.None));
            Assert.That(glue.State(hat), Is.EqualTo(VgGlueState.None));

            // Soap.
            var soap = entMan.SpawnEntity("Soap", At(3, 3));
            glue.GlueAct(heldItem, TimeSpan.FromMinutes(3), VgGlueState.Temp);
            Assert.That(hands.TryPickupAnyHand(other0, soap));
            interaction.InteractUsing(other0, soap, splashed, At(7, 5));
            Assert.That(glue.State(heldItem), Is.EqualTo(VgGlueState.None), "soap on someone cleans what they hold");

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

        // vg13's sink: four seconds under the tap washes the glue off an item, even one stuck to the hand.
        EntityUid washer = default, stuck = default;
        await server.WaitAssertion(() =>
        {
            var sink = entMan.SpawnEntity("VgSink", At(9, 1));
            washer = entMan.SpawnEntity("MobHuman", At(9, 2));
            stuck = entMan.SpawnEntity("Wrench", At(9, 2));
            glue.GlueAct(stuck, TimeSpan.FromMinutes(3), VgGlueState.Temp);
            Assert.That(hands.TryPickupAnyHand(washer, stuck));
            Assert.That(hands.TryDrop(washer, stuck), Is.False);
            interaction.InteractUsing(washer, stuck, sink, At(9, 1));
            Assert.That(entMan.GetComponent<Content.Shared._VG.Machines.VgSinkComponent>(sink).Busy, "the wash started");
            Assert.That(glue.State(stuck), Is.EqualTo(VgGlueState.Temp), "washing takes a while");
        });

        await server.WaitRunTicks(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(glue.State(stuck), Is.EqualTo(VgGlueState.None), "washed at the sink");
            Assert.That(hands.TryDrop(washer, stuck));
        });

        await pair.CleanReturnAsync();
    }
}
