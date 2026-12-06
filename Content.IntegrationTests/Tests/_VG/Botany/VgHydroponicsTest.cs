using Content.Server._VG.NanoUI;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>
///     vg13 hydroponics: plant lines, produce, seed packets and trays (VgHydroTraySystem).
/// </summary>
public sealed class VgHydroponicsTest : InteractionTest
{
    private const string Tray = "HydroponicsTray";
    private const string AppleSeeds = "VgSeedsAppleseed";
    private const string Apple = "VgProduceApple";

    private async Task<Entity<VgHydroTrayComponent>> SpawnTray()
    {
        await SpawnTarget(Tray);
        var uid = SEntMan.GetEntity(Target!.Value);
        return (uid, SEntMan.GetComponent<VgHydroTrayComponent>(uid));
    }

    /// <summary>Runs plant cycles straight away.</summary>
    private async Task Cycles(Entity<VgHydroTrayComponent> tray, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await Server.WaitPost(() => tray.Comp.ForceUpdate = true);
            await RunTicks(1);
        }
    }

    [Test]
    public async Task SeedLinesAreComplete()
    {
        var protos = Server.ResolveDependency<IPrototypeManager>();
        foreach (var seed in protos.EnumeratePrototypes<VgSeedPrototype>())
        {
            foreach (var product in seed.Seed.Products)
                Assert.That(protos.HasIndex(product), $"{seed.ID} grows {product}, which doesn't exist");
            foreach (var mutant in seed.Seed.Mutants)
                Assert.That(protos.HasIndex<VgSeedPrototype>(mutant), $"{seed.ID} mutates into {mutant}, which doesn't exist");
        }
    }

    [Test]
    public async Task ProduceTakesItsLinesChemicals()
    {
        // vg13 apple: nutriment 1 + round(potency 10 / 10) = 2 units, a bite of 1 + round(2 / 2) = 2.
        var apple = await SpawnEntity(Apple, SEntMan.GetCoordinates(PlayerCoords));
        await RunTicks(1);
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(apple, VgGrownSystem.Solution, out _, out var solution));
        Assert.That(solution!.GetTotalPrototypeQuantity("Nutriment"), Is.EqualTo(FixedPoint2.New(2)));
        Assert.That(SEntMan.GetComponent<VgFoodComponent>(apple).BiteSize, Is.EqualTo(2f));
    }

    [Test]
    public async Task PacketsAreNamedForTheirLine()
    {
        var packet = await SpawnEntity(AppleSeeds, SEntMan.GetCoordinates(PlayerCoords));
        await RunTicks(1);
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(packet).EntityName, Is.EqualTo("packet of apple seeds"));
        Assert.That(SEntMan.GetComponent<VgSeedPacketComponent>(packet).Rsi, Does.EndWith("apple.rsi"));
    }

    [Test]
    public async Task PlantGrowHarvest()
    {
        var tray = await SpawnTray();
        await InteractUsing(AppleSeeds);
        Assert.That(tray.Comp.Seed, Is.Not.Null);
        Assert.That(tray.Comp.Seed!.SeedName, Is.EqualTo("apple"));
        Assert.That(tray.Comp.PlantHealth, Is.EqualTo(tray.Comp.Seed.Endurance));

        // Keep it fed and watered while it grows to its first harvest (apple: maturation 6, production 6).
        for (var i = 0; i < 60 && tray.Comp.Harvest == 0; i++)
        {
            await Server.WaitPost(() =>
            {
                tray.Comp.WaterLevel = 100;
                tray.Comp.NutrientLevel = 100;
                tray.Comp.WeedLevel = 0;
                tray.Comp.PestLevel = 0;
            });
            await Cycles(tray, 1);
        }

        Assert.That(tray.Comp.Harvest, Is.GreaterThan(0), "The apple tree should fruit");
        Assert.That(tray.Comp.Visuals.PlantState, Is.EqualTo("harvest"));

        var before = SEntMan.EntityQuery<VgGrownComponent>().Count();
        await Interact();
        var after = SEntMan.EntityQuery<VgGrownComponent>().Count();
        Assert.That(after - before, Is.EqualTo(5), "An apple tree yields 5 apples");
        Assert.That(tray.Comp.Harvest, Is.Zero);
        Assert.That(tray.Comp.Seed, Is.Not.Null, "Apple trees fruit again");
    }

    [Test]
    public async Task ReagentsFeedTheTray()
    {
        var tray = await SpawnTray();
        await Server.WaitPost(() =>
        {
            tray.Comp.WaterLevel = 10;
            tray.Comp.NutrientLevel = 10;
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(tray.Owner, tray.Comp.Solution, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Water", FixedPoint2.New(10), out _);
            solutions.TryAddReagent(soln.Value, "EZNutrient", FixedPoint2.New(5), out _);
        });

        // A unit of each a machinery tick: water +2 each, EZ nutrient +10 each.
        await Cycles(tray, 5);
        Assert.That(tray.Comp.WaterLevel, Is.EqualTo(20f));
        Assert.That(tray.Comp.NutrientLevel, Is.EqualTo(60f));
    }

    [Test]
    public async Task PlantBGoneKills()
    {
        var tray = await SpawnTray();
        await InteractUsing(AppleSeeds);
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(tray.Owner, tray.Comp.Solution, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "PlantBGone", FixedPoint2.New(1), out _);
        });
        await Cycles(tray, 1);
        Assert.That(tray.Comp.Dead);
        Assert.That(tray.Comp.Visuals.PlantState, Is.EqualTo("dead"));

        // A dead plant comes out by hand.
        await Interact();
        Assert.That(tray.Comp.Seed, Is.Null);
    }

    [Test]
    public async Task MutationsDivergeTheLine()
    {
        var tray = await SpawnTray();
        await InteractUsing(AppleSeeds);
        await Server.WaitPost(() =>
        {
            tray.Comp.Age = 10; // too old to turn into another species
            var system = SEntMan.System<VgHydroTraySystem>();
            system.Mutate(tray, VgPlantGene.Ecophysiology);
        });

        Assert.That(tray.Comp.SeedProto, Is.Null);
        Assert.That(tray.Comp.Seed!.DisplayName, Is.EqualTo("mutant apple tree"));
        Assert.That(tray.Comp.Seed.Roundstart, Is.False);

        // The prototype's line is untouched.
        var proto = Server.ResolveDependency<IPrototypeManager>().Index<VgSeedPrototype>("VgSeedApple");
        Assert.That(proto.Seed.DisplayName, Is.EqualTo("apple tree"));
    }

    [Test]
    public async Task YoungPlantsMutateIntoTheirVarieties()
    {
        var tray = await SpawnTray();
        await InteractUsing(AppleSeeds);
        await Server.WaitPost(() => SEntMan.System<VgHydroTraySystem>().Mutate(tray, VgPlantGene.Phytochemistry));
        Assert.That(tray.Comp.SeedProto?.Id, Is.AnyOf("VgSeedPoisonapple", "VgSeedGoldapple", "VgSeedCrabapple"));
    }

    [Test]
    public async Task SamplesMakePackets()
    {
        var tray = await SpawnTray();
        await InteractUsing(AppleSeeds);
        var before = SEntMan.EntityQuery<VgSeedPacketComponent>().Count();
        await InteractUsing("Wirecutter");
        Assert.That(SEntMan.EntityQuery<VgSeedPacketComponent>().Count(), Is.EqualTo(before + 1));
        Assert.That(tray.Comp.PlantHealth, Is.LessThan(tray.Comp.Seed!.Endurance));
    }

    [Test]
    public async Task AnalyzerReportsTheLine()
    {
        await SpawnTarget(AppleSeeds);
        await InteractUsing("PlantAnalyzer");
        var analyzer = SEntMan.EntityQuery<VgPlantAnalyzerComponent>().Single();
        Assert.That(analyzer.FormTitle, Does.StartWith("apple (#"));
        Assert.That(analyzer.LastData, Does.Contain("Plant data for apple"));
        Assert.That(analyzer.LastData, Does.Contain("Endurance"));
        // The window's scan: the packet's genes, what it will grow, no tray.
        Assert.That(analyzer.LastScan, Is.Not.Null);
        Assert.That(analyzer.LastScan!.Seed.SeedName, Is.EqualTo("apple"));
        Assert.That(analyzer.LastScan.ShowProduces);
        Assert.That(analyzer.LastScan.Tray, Is.Null);
        var uid = SEntMan.EntityQuery<VgPlantAnalyzerComponent>().Select(c => c.Owner).Single();
        await Server.WaitAssertion(() =>
            Assert.DoesNotThrow(() => SEntMan.System<VgNanoUiSystem>().GetData(uid, SPlayer), "the window has data"));

        // Scanning a growing tray fills in the tray's bars too.
        await SpawnTray();
        await InteractUsing(AppleSeeds);
        await InteractUsing("PlantAnalyzer");
        var trayScan = SEntMan.EntityQuery<VgPlantAnalyzerComponent>().Single(c => c.LastScan?.Tray != null);
        await Server.WaitAssertion(() =>
            Assert.DoesNotThrow(() => SEntMan.System<VgNanoUiSystem>().GetData(trayScan.Owner, SPlayer), "the tray window has data"));
    }
}
