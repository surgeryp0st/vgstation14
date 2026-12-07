#nullable enable
using System.Linq;
using Content.Shared._VG.Drinks;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>SS14 item ids that are vg13's items now.</summary>
[TestFixture]
public sealed class VgItemAliasTest
{
    [Test]
    public async Task DonutBoxIsVg13s()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var box = entMan.SpawnEntity("FoodBoxDonut", map.GridCoords);
            var storage = entMan.GetComponent<StorageComponent>(box);
            var inside = storage.Container.ContainedEntities.Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype!.ID).ToList();
            Assert.That(inside, Has.Count.EqualTo(6));
            Assert.That(inside, Is.All.EqualTo("VgFoodDonutNormal"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(box).EntityPrototype!.Parents, Does.Contain("VgFoodBoxDonut"));

            var goggles = entMan.SpawnEntity("ClothingEyesGlassesChemical", map.GridCoords);
            Assert.That(entMan.GetComponent<MetaDataComponent>(goggles).EntityName, Is.EqualTo("science goggles"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>vg13's drinking glass takes the drink's name, description and sprite; SS14's container ids are vg13's.</summary>
    [Test]
    public async Task DrinkingGlassFollowsTheDrink()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        EntityUid glass = default;
        await server.WaitAssertion(() =>
        {
            glass = entMan.SpawnEntity("DrinkGlass", map.GridCoords);
            var meta = entMan.GetComponent<MetaDataComponent>(glass);
            Assert.That(meta.EntityName, Is.EqualTo("drinking glass"));

            Assert.That(solutions.TryGetSolution(glass, "drink", out var soln, out var solution));
            Assert.That(solution!.MaxVolume, Is.EqualTo(FixedPoint2.New(50)));
            Assert.That(solutions.TryAddReagent(soln!.Value, "Beer", 20, out _));
            Assert.That(meta.EntityName, Is.EqualTo("glass of beer"));
            Assert.That(meta.EntityDescription, Is.EqualTo("A cold pint of pale lager."));

            // vg13: ice that isn't most of the drink.
            var iced = entMan.SpawnEntity("DrinkGlass", map.GridCoords);
            Assert.That(solutions.TryGetSolution(iced, "drink", out var icedSoln, out _));
            Assert.That(solutions.TryAddReagent(icedSoln!.Value, "Water", 20, out _));
            Assert.That(solutions.TryAddReagent(icedSoln.Value, "Ice", 5, out _));
            Assert.That(entMan.GetComponent<MetaDataComponent>(iced).EntityName, Is.EqualTo("glass of water on the rocks"));

            foreach (var (id, name, volume) in new[]
                     {
                         ("Beaker", "beaker", 50), ("LargeBeaker", "large beaker", 100), ("Bucket", "plastic bucket", 150),
                         ("SprayBottleSpaceCleaner", "space cleaner", 250), ("DrinkShaker", "Shaker", 100),
                         ("DrinkFlask", "Captain's flask", 60), ("Hypospray", "hypospray", 30),
                     })
            {
                var item = entMan.SpawnEntity(id, map.GridCoords);
                Assert.That(entMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo(name), id);
                var found = false;
                foreach (var (_, s) in solutions.EnumerateSolutions(item))
                {
                    found |= s.Comp.Solution.MaxVolume == FixedPoint2.New(volume);
                }
                Assert.That(found, id);
            }
        });

        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var uid = client.EntMan.GetEntity(entMan.GetNetEntity(glass));
            var sprites = client.EntMan.System<SpriteSystem>();
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            Assert.That(sprites.LayerMapTryGet((uid, sprite), VgGlassLayers.Base, out var layer, false));
            Assert.That(sprite[layer].RsiState.Name, Is.EqualTo("beerglass"));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetSolution(glass, "drink", out var soln, out _));
            solutions.RemoveAllSolution(soln!.Value);
            Assert.That(entMan.GetComponent<MetaDataComponent>(glass).EntityName, Is.EqualTo("drinking glass"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(glass).EntityDescription, Is.EqualTo("Your standard drinking glass."));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>SS14's boxes, first-aid kits and toolboxes are vg13's, with vg13's contents.</summary>
    [Test]
    public async Task StorageIsVg13s()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var (id, name, count) in new[]
                     {
                         ("BoxCardboard", "box", 0), ("BoxBeaker", "beaker box", 7), ("BoxBodyBag", "body bag kit", 6),
                         ("FoodBoxDonkpocket", "box of donk-pockets", 6), ("BoxSyringe", "syringes", 7),
                         ("BoxInflatable", "inflatable barrier box", 7), ("MonkeyCubeBox", "monkey cube box", 6),
                         ("Medkit", "First-Aid (empty)", 0), ("MedkitFilled", "first-aid kit", 6),
                         ("MedkitBurnFilled", "fire first-aid kit", 7), ("MedkitToxinFilled", "toxin first-aid kit", 7),
                         ("MedkitOxygenFilled", "oxygen deprivation first-aid kit", 7),
                         ("VgFirstAidInternalBleed", "internal bleeding first-aid kit", 4),
                         ("ToolboxEmergencyFilled", "emergency toolbox", 4), ("ToolboxMechanicalFilled", "mechanical toolbox", 6),
                         ("ToolboxElectricalFilled", "electrical toolbox", 6),
                     })
            {
                var item = entMan.SpawnEntity(id, map.GridCoords);
                Assert.That(entMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo(name), id);
                Assert.That(entMan.GetComponent<StorageComponent>(item).Container.ContainedEntities, Has.Count.EqualTo(count), id);
            }
        });

        await pair.CleanReturnAsync();
    }
}
