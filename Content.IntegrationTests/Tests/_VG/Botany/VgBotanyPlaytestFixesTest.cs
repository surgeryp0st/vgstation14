using System.Collections.Generic;
using System.Linq;
using Content.Client._VG.NanoUI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.NanoUI;
using Content.Shared.Examine;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>
///     Botany fixes from a playtest (2026-12-06): vg13 bag gathering, vg13 clovers, vg13 reagent examine, and the
///     NanoUI sprites on product lines.
/// </summary>
public sealed class VgBotanyPlaytestFixesTest : InteractionTest
{
    /// <summary>vg13's grinder refines any food, ambrosia included, and starts with a beaker in it.</summary>
    [Test]
    public async Task GrinderTakesAmbrosia()
    {
        await SpawnTarget("KitchenReagentGrinder");
        var grinder = SEntMan.GetComponent<Content.Shared.Kitchen.Components.ReagentGrinderComponent>(STarget!.Value);
        var slots = SEntMan.System<Content.Shared.Containers.ItemSlots.ItemSlotsSystem>();
        Assert.That(slots.GetItemOrNull(STarget.Value, Content.Shared.Kitchen.Components.ReagentGrinderComponent.BeakerSlotId), Is.Not.Null,
            "it starts with a beaker");

        await InteractUsing("VgProduceAmbrosiavulgarisDeus");
        Assert.That(grinder.InputContainer.ContainedEntities, Has.Count.EqualTo(1), "ambrosia deus goes in");
    }

    /// <summary>The playtest's case: ambrosia deus grown and harvested from a tray, then used on the grinder.</summary>
    [Test]
    public async Task GrinderTakesHarvestedAmbrosia()
    {
        await SpawnTarget("HydroponicsTray");
        var trayUid = STarget!.Value;
        var tray = SEntMan.GetComponent<VgHydroTrayComponent>(trayUid);
        await InteractUsing("AmbrosiaDeusSeeds");
        Assert.That(tray.Seed, Is.Not.Null);
        for (var i = 0; i < 80 && tray.Harvest == 0; i++)
        {
            await Server.WaitPost(() =>
            {
                tray.WaterLevel = 100;
                tray.NutrientLevel = 100;
                tray.WeedLevel = 0;
                tray.PestLevel = 0;
                tray.ForceUpdate = true;
            });
            await RunTicks(1);
        }
        Assert.That(tray.Harvest, Is.GreaterThan(0), "it grew");
        await Interact();
        await RunTicks(5);

        var ambrosia = SEntMan.EntityQuery<VgGrownComponent>().Select(c => c.Owner)
            .First(u => SEntMan.GetComponent<MetaDataComponent>(u).EntityPrototype?.ID == "VgProduceAmbrosiavulgarisDeus"
                        && !SEntMan.System<SharedContainerSystem>().IsEntityInContainer(u));
        await SpawnTarget("KitchenReagentGrinder");
        var grinder = SEntMan.GetComponent<Content.Shared.Kitchen.Components.ReagentGrinderComponent>(STarget!.Value);
        await Server.WaitPost(() => SEntMan.System<Content.Server.Hands.Systems.HandsSystem>().TryPickupAnyHand(SPlayer, ambrosia));
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var cAmbrosia = ToClient(ambrosia);
            Assert.That(CEntMan.HasComponent<Content.Shared.Nutrition.Components.EdibleComponent>(cAmbrosia), "the client knows it's food");
            Assert.That(CEntMan.System<Content.Shared._VG.Kitchen.VgGrinderSystem>().CanRefine(cAmbrosia),
                "the client's predicted check agrees with the server's");
        });
        await Interact();
        Assert.That(grinder.InputContainer.ContainedEntities, Does.Contain(ambrosia), "the harvested ambrosia goes in");
    }

    /// <summary>vg13 reagentgrinder attackby(): a plant bag used on the grinder tips its produce in, at once.</summary>
    [Test]
    public async Task PlantBagEmptiesIntoGrinder()
    {
        await SpawnTarget("KitchenReagentGrinder");
        var grinder = SEntMan.GetComponent<Content.Shared.Kitchen.Components.ReagentGrinderComponent>(STarget!.Value);
        EntityUid bag = default;
        await Server.WaitPost(() =>
        {
            bag = SEntMan.SpawnEntity("PlantBag", SEntMan.GetCoordinates(PlayerCoords));
            var storage = SEntMan.System<Content.Shared.Storage.EntitySystems.SharedStorageSystem>();
            for (var i = 0; i < 3; i++)
            {
                var ambrosia = SEntMan.SpawnEntity("VgProduceAmbrosiavulgarisDeus", SEntMan.GetCoordinates(PlayerCoords));
                storage.Insert(bag, ambrosia, out _);
            }
            SEntMan.System<Content.Server.Hands.Systems.HandsSystem>().TryPickupAnyHand(SPlayer, bag);
        });
        await RunTicks(5);
        Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Has.Count.EqualTo(3));

        await Interact(awaitDoAfters: false);
        await RunTicks(5);
        Assert.That(grinder.InputContainer.ContainedEntities, Has.Count.EqualTo(3), "the bag's ambrosia went in");
        Assert.That(SEntMan.GetComponent<StorageComponent>(bag).Container.ContainedEntities, Is.Empty);
    }

    /// <summary>vg13 storage preattack(): a plant bag used on produce takes everything on that tile, at once.</summary>
    [Test]
    public async Task PlantBagGathersTheTile()
    {
        await SpawnTarget("VgProduceApple");
        var coords = SEntMan.GetCoordinates(TargetCoords);
        var others = new List<EntityUid>();
        await Server.WaitPost(() =>
        {
            others.Add(SEntMan.SpawnAtPosition("VgProduceApple", coords));
            others.Add(SEntMan.SpawnAtPosition("VgProduceBanana", coords));
        });
        await RunTicks(5);

        await InteractUsing("PlantBag", awaitDoAfters: false);
        await RunTicks(5);

        var container = SEntMan.System<SharedContainerSystem>();
        Assert.That(container.IsEntityInContainer(STarget!.Value), "the clicked apple went in the bag");
        foreach (var other in others)
        {
            Assert.That(container.IsEntityInContainer(other), "everything else on the tile went in too");
        }
        Assert.That(SEntMan.EntityQuery<Content.Shared.DoAfter.DoAfterComponent>()
            .SelectMany(d => d.DoAfters.Values).Any(), Is.False, "with no do-after");
    }

    /// <summary>vg13 clovers: a leaf count from zero to seven, its name and its sprite (never the bare stalk by default).</summary>
    [Test]
    public async Task CloversHaveLeaves()
    {
        await SpawnTarget("VgProduceClover");
        var clover = SEntMan.GetComponent<VgCloverComponent>(STarget!.Value);
        Assert.That(clover.Leaves, Is.InRange(0, 7));
        if (clover.Leaves == 3)
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(STarget.Value).EntityName, Is.EqualTo("clover"));
        else
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(STarget.Value).EntityName, Does.EndWith("-leaf clover"));
    }

    /// <summary>vg13 get_examine(): every reagent by name and amount.</summary>
    [Test]
    public async Task ExamineNamesTheReagents()
    {
        await SpawnTarget("VgBottleEZNutrient");
        await Server.WaitAssertion(() =>
        {
            var examine = SEntMan.System<ExamineSystemShared>();
            var text = examine.GetExamineText(STarget!.Value, SPlayer).ToMarkup();
            Assert.That(text, Does.Contain("It contains:"));
            Assert.That(text, Does.Contain("30 units of"));
        });
    }

    /// <summary>
    ///     The NutriMax window's data: each product's prototype goes to the window as its id text, which &lt;sprite proto&gt;
    ///     draws (a prototype id sent as a map drew an empty box), and the fertilizers carry vg13's names.
    /// </summary>
    [Test]
    public async Task NutriMaxSendsSpritesAndNames()
    {
        await SpawnTarget("VendingMachineNutri");
        await Server.WaitAssertion(() =>
        {
            var data = SEntMan.System<Content.Server._VG.NanoUI.VgNanoUiSystem>().GetData(STarget!.Value, SPlayer);
            var products = data.Fields!["categories"].Items!.SelectMany(c => c.Fields!["products"].Items!).ToList();
            Assert.That(products, Is.Not.Empty);
            foreach (var product in products)
            {
                var proto = product.Fields!["proto"];
                Assert.That(proto.Kind, Is.EqualTo(VgNanoKind.Text), "the prototype is sent as text");
                Assert.That(proto.Text, Is.EqualTo(product.Fields["id"].Text));
            }
            var names = products.Select(p => p.Fields!["name"].Text).ToList();
            Assert.That(names, Does.Contain("E-Z-Nutrient Bottle"));
            Assert.That(names, Does.Contain("Left 4 Zed Bottle"));
            Assert.That(names, Does.Contain("Robust Harvest Bottle"));
        });
    }

    /// <summary>A NanoUI &lt;sprite proto&gt; on a product line draws the item: it holds a spawned entity with a sprite.</summary>
    [Test]
    public async Task NanoProductSpritesHaveEntities()
    {
        VgNanoWindow window = default!;
        await Client.WaitPost(() =>
        {
            // The vending window with its sample data (what vgnano_preview vending shows).
            var res = Client.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>();
            using var reader = new System.IO.StreamReader(res.ContentFileRead(VgNanoTemplateSystem.Root / "samples" / "vending.yml"));
            var data = VgNanoYaml.Parse(reader.ReadToEnd());
            window = new VgNanoWindow();
            window.OpenCentered();
            window.ShowPreview("vending", data);
        });
        await RunTicks(10);

        await Client.WaitAssertion(() =>
        {
            var views = Descendants(window).OfType<EntityPrototypeView>().ToList();
            Assert.That(views, Is.Not.Empty, "the template drew a sprite box");
            foreach (var view in views)
            {
                Assert.That(view.Entity, Is.Not.Null, "the sprite box holds an entity");
                var sprite = view.Entity!.Value.Comp1;
                Assert.That(sprite.Visible, "its sprite is visible");
                Assert.That(sprite.AllLayers.Any(l => l.Visible && l.RsiState.IsValid), "with a drawn layer");
                Assert.That(view.Size.X, Is.GreaterThan(0), "and the box has room");
            }
            window.Close();
        });
    }

    /// <summary>
    ///     A playtest bug: seeds put in the extractor, and its window showed only the sort button (the renderer took the
    ///     scroll area's scrollbars out, and it drew its content at 0x0).
    /// </summary>
    [Test]
    public async Task SeedStorageListsItsSeeds()
    {
        await SpawnTarget("SeedExtractor");
        var extractor = STarget!.Value;
        await Server.WaitPost(() => SEntMan.System<Content.Shared.Power.EntitySystems.SharedPowerReceiverSystem>().SetNeedsPower(extractor, false));
        await InteractUsing("VgSeedsAppleseed");
        await InteractUsing("VgSeedsAppleseed");
        await InteractUsing("AmbrosiaDeusSeeds");

        VgNanoValue data = default!;
        await Server.WaitAssertion(() =>
        {
            data = SEntMan.System<Content.Server._VG.NanoUI.VgNanoUiSystem>().GetData(extractor, SPlayer);
            Assert.That(data.Fields!["piles"].Items, Has.Count.EqualTo(2), "two piles stored");
        });

        VgNanoWindow window = default!;
        await Client.WaitPost(() =>
        {
            window = new VgNanoWindow();
            window.OpenCentered();
            window.ShowPreview("seed_storage", data);
        });
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.View.Errors, Is.Empty, string.Join(", ", window.View.Errors));
            var texts = Descendants(window).OfType<Label>().Where(l => l.Visible && l.Size.Y > 0).Select(l => l.Text ?? "").ToList();
            texts.AddRange(Descendants(window).OfType<RichTextLabel>().Where(l => l.Visible && l.Size.Y > 0).Select(l => l.GetMessage() ?? ""));
            Assert.That(texts, Has.Some.Contains("apple"), "the apple pile is drawn");
            Assert.That(texts, Has.Some.Contains("Lifespan"), "with its columns");
            window.Close();
        });
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        foreach (var child in control.Children)
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }
}
