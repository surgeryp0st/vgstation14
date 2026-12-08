using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Genetics;
using Content.Server._VG.Status;
using Content.Shared._VG.Body;
using Content.Shared._VG.Life;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 human Life() odds and ends (VgHumanLifeSystem) and vomit() (VgVomitSystem).
/// </summary>
[TestFixture]
public sealed class VgHumanLifeTest
{
    private static void LifeTick(IEntityManager entMan, EntityUid uid)
    {
        var ev = new VgLifeTickEvent(1);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    private static EntityUid Mob(IEntityManager entMan, EntityCoordinates at, string proto = "MobHuman")
    {
        var mob = entMan.SpawnEntity(proto, at);
        // The test map is vacuum.
        entMan.RemoveComponent<Content.Shared._VG.Breathing.VgBreathingComponent>(mob);
        entMan.RemoveComponent<Content.Shared._VG.Temperature.VgBodyTemperatureComponent>(mob);
        return mob;
    }

    private static void Inject(IEntityManager entMan, EntityUid uid, string reagent, float amount)
    {
        entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>().TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
    }

    private static float Amount(IEntityManager entMan, EntityUid uid, string reagent)
    {
        var bloodstream = entMan.GetComponent<BloodstreamComponent>(uid);
        entMan.System<SharedSolutionContainerSystem>().ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals);
        return chemicals!.GetTotalPrototypeQuantity(reagent).Float();
    }

    private static float Damage(IEntityManager entMan, EntityUid uid, string type)
    {
        return entMan.System<DamageableSystem>().GetAllDamage(uid).DamageDict.GetValueOrDefault(type).Float();
    }

    /// <summary>
    ///     vg13 vomit on the floor (there are no puddles).
    /// </summary>
    private static int Puddles(IEntityManager entMan)
    {
        return entMan.EntityQuery<Content.Shared._VG.Cleaning.VgCleanableComponent>().Count();
    }

    [Test]
    public async Task Vomit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();

        // A hairball: the retching, and nothing on the floor or out of the stomach.
        EntityUid tajaran = default;
        await server.WaitPost(() =>
        {
            tajaran = Mob(entMan, map.GridCoords, "MobTajaran");
            var ev = new VgVomitEvent(true, Hairball: true);
            entMan.EventBus.RaiseLocalEvent(tajaran, ref ev);
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgNutritionComponent>(tajaran).Nutrition, Is.EqualTo(400));
            Assert.That(Puddles(entMan), Is.Zero);
            entMan.DeleteEntity(tajaran);
        });

        // Into a beaker on the tile: vomit and a tenth of each reagent in the blood and a unit more, bar thallium.
        EntityUid human = default;
        EntityUid beaker = default;
        var blood = 0f;
        await server.WaitPost(() =>
        {
            human = Mob(entMan, map.GridCoords);
            beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            Inject(entMan, human, "Iron", 20);
            Inject(entMan, human, "thallium", 10);
            blood = entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>().GetBloodLevel(human);

            var ev = new VgVomitEvent(true);
            entMan.EventBus.RaiseLocalEvent(human, ref ev);
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetRefillableSolution(beaker, out _, out var contents));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VgNutritionComponent>(human).Nutrition, Is.EqualTo(360));
                Assert.That(Puddles(entMan), Is.Zero);
                Assert.That(contents!.GetTotalPrototypeQuantity("Vomit").Float(), Is.InRange(3, 10));
                Assert.That(contents.GetTotalPrototypeQuantity("Iron").Float(), Is.EqualTo(3).Within(0.01f));
                Assert.That(contents.GetTotalPrototypeQuantity("thallium").Float(), Is.Zero);
                Assert.That(Amount(entMan, human, "Iron"), Is.EqualTo(17).Within(0.01f));
                Assert.That(Amount(entMan, human, "thallium"), Is.EqualTo(10).Within(0.01f));
                Assert.That(entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>().GetBloodLevel(human), Is.EqualTo(blood).Within(0.001f));
            });
            entMan.DeleteEntity(beaker);
            entMan.DeleteEntity(human);
        });

        // Onto the floor.
        await server.WaitPost(() =>
        {
            human = Mob(entMan, map.GridCoords);
            Inject(entMan, human, "Iron", 20);
            var ev = new VgVomitEvent(true);
            entMan.EventBus.RaiseLocalEvent(human, ref ev);
        });
        await server.WaitRunTicks(10);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Puddles(entMan), Is.EqualTo(1));
                Assert.That(Amount(entMan, human, "Iron"), Is.EqualTo(17).Within(0.01f));
                Assert.That(entMan.GetComponent<VgNutritionComponent>(human).Nutrition, Is.EqualTo(360));
            });

            // vg13 add_vomit_floor(active = 1): a pool holding the vomit and what came up with it.
            var puddle = entMan.EntityQuery<Content.Shared._VG.Cleaning.VgCleanableComponent>().Single();
            Assert.That(solutions.TryGetSolution(puddle.Owner, "vomit", out _, out var spilled));
            Assert.That(spilled!.GetTotalPrototypeQuantity("Vomit").Float(), Is.InRange(2, 5));
            Assert.That(spilled.GetTotalPrototypeQuantity("Iron").Float(), Is.EqualTo(3).Within(0.01f));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LifeOddsAndEnds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var genetics = entMan.System<VgGeneticsSystem>();
        var status = entMan.System<VgStatusSystem>();
        var damageable = entMan.System<DamageableSystem>();

        EntityUid sleeper = default;
        EntityUid tripper = default;
        await server.WaitAssertion(() =>
        {
            // No liver: a point of toxin a tick.
            var human = Mob(entMan, map.GridCoords);
            entMan.GetComponent<VgBodyComponent>(human).Organs.Remove(VgOrgans.Liver);
            var before = Damage(entMan, human, "Toxin");
            LifeTick(entMan, human);
            Assert.That(Damage(entMan, human, "Toxin"), Is.EqualTo(before + 1).Within(0.01f));
            entMan.DeleteEntity(human);

            // Too much toxin comes back up.
            human = Mob(entMan, map.GridCoords);
            var toxin = new DamageSpecifier();
            toxin.DamageDict["Toxin"] = 50;
            damageable.TryChangeDamage(human, toxin, true);
            LifeTick(entMan, human);
            Assert.That(entMan.TryGetComponent<VgVomitingComponent>(human, out var vomiting) && vomiting.Stage == VgVomitStage.Nauseous);
            entMan.DeleteEntity(human);

            // 50 rads take the hair and the beard.
            human = Mob(entMan, map.GridCoords);
            genetics.SetHairStyle(human, HumanoidVisualLayers.Hair, "VgHairShort");
            Assert.That(genetics.GetHairStyle(human, HumanoidVisualLayers.Hair), Is.EqualTo("VgHairShort"));
            entMan.System<VgRadiationSystem>().SetDose(human, 60, 0);
            LifeTick(entMan, human);
            Assert.That(genetics.GetHairStyle(human, HumanoidVisualLayers.Hair), Is.Null);
            Assert.That(genetics.GetHairStyle(human, HumanoidVisualLayers.FacialHair), Is.Null);
            entMan.DeleteEntity(human);

            // Spaghetti in a pocket spills sooner or later.
            human = Mob(entMan, map.GridCoords);
            var inventory = entMan.System<InventorySystem>();
            var suit = entMan.SpawnEntity("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "jumpsuit", silent: true, force: true));
            var spaghetti = entMan.SpawnEntity("VgFoodBoiledspaghetti", map.GridCoords);
            Assert.That(inventory.TryEquip(human, spaghetti, "pocket1", silent: true, force: true));
            for (var i = 0; i < 600 && !entMan.Deleted(spaghetti) && !entMan.IsQueuedForDeletion(spaghetti); i++)
            {
                LifeTick(entMan, human);
            }

            Assert.That(entMan.Deleted(spaghetti) || entMan.IsQueuedForDeletion(spaghetti));
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "VgSpaghettiSpill"), Is.EqualTo(1));
            entMan.DeleteEntity(human);

            // A slime person takes on the colour of what's in them, and never holds more than 450 nutrition.
            var slime = Mob(entMan, map.GridCoords, "MobSlimePerson");
            var skin = genetics.GetSkinColor(slime);
            Assert.That(skin, Is.Not.Null);
            Inject(entMan, slime, "Iron", 100);
            entMan.System<VgNutritionSystem>().AddNutrition(slime, 200);
            LifeTick(entMan, slime);
            Assert.That(genetics.GetSkinColor(slime), Is.Not.EqualTo(skin));
            Assert.That(entMan.GetComponent<VgNutritionComponent>(slime).Nutrition, Is.EqualTo(450));
            entMan.DeleteEntity(slime);

            // Sleepers dream.
            sleeper = Mob(entMan, map.GridCoords);
            status.Sleep(sleeper, 5000);
            var life = entMan.GetComponent<VgHumanLifeComponent>(sleeper);
            for (var i = 0; i < 600 && !life.Dreaming; i++)
            {
                LifeTick(entMan, sleeper);
            }

            Assert.That(entMan.System<MobStateSystem>().IsAlive(sleeper));
            Assert.That(life.Dreaming);
            Assert.That(life.DreamsSeen, Has.Count.EqualTo(1));
            status.WakeUp(sleeper);

            // Drugs wear off.
            tripper = Mob(entMan, map.GridCoords);
            status.Druggy(tripper, 1);
            LifeTick(entMan, tripper);
            Assert.That(entMan.GetComponent<VgHumanLifeComponent>(tripper).Druggy);
        });

        // The dream is over 4 to 7 seconds after its image, the sleeper not being paralysed.
        await server.WaitRunTicks(800);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgHumanLifeComponent>(sleeper).Dreaming, Is.False);
            Assert.That(entMan.GetComponent<VgHumanLifeComponent>(tripper).Druggy, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     vg13 get_lumcount() on the server, and what a diona makes of it.
    /// </summary>
    [Test]
    public async Task LightAndPhotosynthesis()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var light = entMan.System<Content.Server._VG.Lighting.VgLightLevelSystem>();
        var lights = entMan.System<SharedPointLightSystem>();
        var nutritionSys = entMan.System<VgNutritionSystem>();

        await server.WaitAssertion(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 6; x++)
            {
                mapSys.SetTile(map.Grid, map.Grid.Comp, new Vector2i(x, 0), plating);
            }

            EntityCoordinates At(int x) => mapSys.GridTileToLocal(map.Grid, map.Grid.Comp, new Vector2i(x, 0));

            // No light at all: pitch black on the station, half lit off it.
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(3, 0)), Is.Zero);
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(3, 5)), Is.EqualTo(0.5f));

            // In the dark a diona loses 5 nutrition a tick on top of what it burns, and heals nothing.
            var diona = Mob(entMan, At(3), "MobDiona");
            var hurt = new DamageSpecifier();
            hurt.DamageDict["Brute"] = 30;
            entMan.System<DamageableSystem>().TryChangeDamage(diona, hurt, true);
            var brute = Damage(entMan, diona, "Brute");
            Assert.That(brute, Is.GreaterThan(20));
            var nutrition = nutritionSys.GetNutrition(diona);
            LifeTick(entMan, diona);
            Assert.That(nutritionSys.GetNutrition(diona), Is.LessThanOrEqualTo(nutrition - 5));
            // (Wounds close a little by themselves.)
            Assert.That(Damage(entMan, diona, "Brute"), Is.GreaterThan(brute - 1));
            brute = Damage(entMan, diona, "Brute");

            // A light tube's light (range 6, power 1.5, white) three tiles off, by vg13's falloff.
            var lamp = entMan.SpawnEntity(null, At(0));
            var comp = lights.EnsureLight(lamp);
            lights.SetRadius(lamp, 6, comp);
            lights.SetEnergy(lamp, 1.5f, comp);
            lights.SetColor(lamp, Color.White, comp);
            lights.SetEnabled(lamp, true, comp);
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(3, 0)), Is.EqualTo(0.6984f).Within(0.002f));
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(0, 0)), Is.EqualTo(1));

            // Lit, the diona feeds (light * 10 - 5 = 1.98) but that isn't enough to heal by.
            nutrition = nutritionSys.GetNutrition(diona);
            LifeTick(entMan, diona);
            Assert.That(nutritionSys.GetNutrition(diona), Is.GreaterThan(nutrition));
            Assert.That(Damage(entMan, diona, "Brute"), Is.GreaterThan(brute - 1));
            brute = Damage(entMan, diona, "Brute");

            // Under the lamp it heals 5 a tick.
            entMan.System<SharedTransformSystem>().SetCoordinates(diona, At(0));
            LifeTick(entMan, diona);
            Assert.That(Damage(entMan, diona, "Brute"), Is.InRange(brute - 6, brute - 5));

            // A wall is lit itself, the tile behind it shares its corners, and nothing past that sees the lamp.
            entMan.SpawnEntity("WallSolid", At(1));
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(1, 0)), Is.GreaterThan(0.5f));
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(2, 0)), Is.InRange(0.1f, 0.6f));
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(3, 0)), Is.Zero);

            // Switched off, it's dark again.
            lights.SetEnabled(lamp, false, comp);
            Assert.That(light.GetLumcount(map.Grid, new Vector2i(0, 0)), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    ///     The body's own blood isn't a chemical to metabolise.
    /// </summary>
    [Test]
    public async Task BloodStaysIn()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var bloodstream = entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>();

        await server.WaitAssertion(() =>
        {
            var human = Mob(entMan, map.GridCoords);
            var before = bloodstream.GetBloodLevel(human);
            for (var i = 0; i < 50; i++)
            {
                LifeTick(entMan, human);
            }

            Assert.That(bloodstream.GetBloodLevel(human), Is.EqualTo(before).Within(0.001f));
        });

        await pair.CleanReturnAsync();
    }
}
