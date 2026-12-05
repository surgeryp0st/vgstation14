using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Machines;
using Content.Shared._VG.Cloning;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Machines;
using Content.Shared.Conveyor;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG.Machines;

/// <summary>vg13 stock parts, RefreshParts(), the RPED, and conveyor_act().</summary>
public sealed class VgMachinePartsTest : InteractionTest
{
    private VgMachinePartsSystem Parts => SEntMan.System<VgMachinePartsSystem>();

    /// <summary>A bluespace RPED in hand holding <paramref name="parts"/>.</summary>
    private async Task<EntityUid> Rped(params string[] parts)
    {
        var rped = SEntMan.GetEntity(await PlaceInHands("VgPartReplacerBluespace"));
        await Server.WaitPost(() =>
        {
            var storage = SEntMan.System<SharedStorageSystem>();
            foreach (var part in parts)
            {
                var uid = SEntMan.SpawnEntity(part, SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
                Assert.That(storage.Insert(rped, uid, out _, playSound: false), $"{part} fits in the RPED");
            }
        });
        return rped;
    }

    [Test]
    public async Task ProcessorReadsItsParts()
    {
        await SpawnTarget("VgFoodProcessor");
        var processor = STarget!.Value;
        var comp = SEntMan.GetComponent<VgProcessorComponent>(processor);
        Assert.That(Parts.Sum(processor, VgPartKind.Manipulator), Is.EqualTo(2), "built with vg13's two basic manipulators");
        Assert.That(comp.ContentLimit, Is.EqualTo(3));
        Assert.That(comp.TimeCoeff, Is.EqualTo(1f));

        var rped = await Rped("VgScanningModuleBluespace", "VgManipulatorFemto", "VgManipulatorFemto", "VgMicroLaserGiga");
        await Interact();
        Assert.That(comp.ContentLimit, Is.EqualTo(12), "3 a scanning module rating");
        Assert.That(comp.TimeCoeff, Is.EqualTo(0.5f / 2f).Within(0.001f), "2 / the manipulators' ratings");

        // The old parts went into the RPED; the laser it has no use for stayed.
        var held = SEntMan.GetComponent<StorageComponent>(rped).Container.ContainedEntities
            .Select(e => SEntMan.GetComponent<VgStockPartComponent>(e)).ToList();
        Assert.That(held.Count(p => p.Rating == 1), Is.EqualTo(3));
        Assert.That(held.Count(p => p.Kind == VgPartKind.MicroLaser), Is.EqualTo(1));
    }

    [Test]
    public async Task MicrowaveLasersAndScanner()
    {
        await SpawnTarget("VgMicrowave");
        var microwave = STarget!.Value;
        var comp = SEntMan.GetComponent<VgMicrowaveComponent>(microwave);
        Assert.That(comp.SpeedMultiplier, Is.EqualTo(1f));
        Assert.That(comp.ScanningPower, Is.Zero);

        await Rped("VgMicroLaserUltra", "VgScanningModulePhasic");
        await Interact();
        Assert.That(comp.SpeedMultiplier, Is.EqualTo(2f), "half a tier above basic per laser");
        Assert.That(comp.ScanningPower, Is.EqualTo(2), "auto-cooking unlocked");
    }

    [Test]
    public async Task TopTierBoozeDispenserMakesKarmotrine()
    {
        await SpawnTarget("BoozeDispenser");
        var dispenser = STarget!.Value;
        var comp = SEntMan.GetComponent<Content.Server._VG.Chemistry.Machines.VgChemDispenserComponent>(dispenser);
        Assert.That(comp.Reagents.Any(r => r.Id == "karmotrine"), Is.False);
        var rate = comp.RechargeRate;

        await Rped("VgScanningModuleBluespace", "VgScanningModuleBluespace", "VgManipulatorFemto", "VgManipulatorFemto",
            "VgMicroLaserGiga", "VgMicroLaserGiga", "VgMicroLaserGiga");
        await Interact();
        Assert.That(Parts.Sum(dispenser, VgPartKind.MicroLaser), Is.EqualTo(12), "lasers swapped");
        Assert.That(comp.Reagents.Any(r => r.Id == "karmotrine"), "every part at tier 4");
        Assert.That(comp.RechargeRate, Is.EqualTo(rate + 4.5f).Within(0.001f), "half a point per laser tier above basic");
    }

    [Test]
    public async Task BeltFeedsTheMicrowave()
    {
        // Belts don't move what floats.
        await AddGravity();
        var beltCoords = SEntMan.GetCoordinates(TargetCoords);
        await SetTile(Plating, TargetCoords);
        var belt = await SpawnEntity("ConveyorBelt", beltCoords);
        EntityUid microwave = default, food = default;
        await Server.WaitPost(() =>
        {
            var xforms = SEntMan.System<SharedTransformSystem>();
            var conveyor = SEntMan.GetComponent<ConveyorComponent>(belt);
            var dir = (xforms.GetWorldRotation(belt) + conveyor.Angle).ToWorldVec().GetDir();
            var ahead = beltCoords.Offset(dir.ToVec());
            var grid = SEntMan.GetComponent<TransformComponent>(belt).GridUid!.Value;
            var gridComp = SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(grid);
            SEntMan.System<Robust.Shared.GameObjects.SharedMapSystem>().SetTile(grid, gridComp, ahead,
                new Robust.Shared.Map.Tile(Server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()[Plating].TileId));
            microwave = SEntMan.SpawnEntity("VgMicrowave", ahead);
            food = SEntMan.SpawnEntity("VgFoodChickenDrumstick", beltCoords);
            conveyor.State = ConveyorState.Forward;
            conveyor.Powered = true;
        });

        await RunTicks(Pair.SecondsToTicks(2));
        var containers = SEntMan.System<SharedContainerSystem>();
        Assert.That(containers.TryGetContainingContainer(food, out var container) && container.Owner == microwave,
            "the belt put the drumstick in the microwave");
    }
    [Test]
    public async Task CloningPodAndDnaModifierParts()
    {
        await SpawnTarget("VgCloningPod");
        var pod = STarget!.Value;
        var comp = SEntMan.GetComponent<VgCloningPodComponent>(pod);
        Assert.That(comp.TimeCoeff, Is.EqualTo(1f));
        Assert.That(comp.ResourceEfficiency, Is.EqualTo(1f));
        Assert.That(comp.Upgraded, Is.False);

        await Rped("VgScanningModuleBluespace", "VgScanningModuleBluespace", "VgManipulatorFemto", "VgManipulatorFemto");
        await Interact();
        Assert.That(comp.TimeCoeff, Is.EqualTo(4f), "half the scanning modules' ratings");
        Assert.That(comp.ResourceEfficiency, Is.EqualTo(4f), "half the manipulators' ratings");
        Assert.That(comp.Upgraded, "all four at tier 4");
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(pod).EntityName, Is.EqualTo("Advanced Cloning Pod"));

        await SpawnTarget("VgDnaScanner");
        var scanner = SEntMan.GetComponent<VgDnaScannerComponent>(STarget!.Value);
        Assert.That(scanner.InjectorCooldown, Is.EqualTo(TimeSpan.FromSeconds(15)));
        await Rped("VgScanningModuleBluespace", "VgManipulatorFemto", "VgMicroLaserGiga");
        await Interact();
        Assert.That(scanner.InjectorCooldown.TotalSeconds, Is.EqualTo(1.5).Within(0.001), "1.5 s off a tier above basic");
    }
}
