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
