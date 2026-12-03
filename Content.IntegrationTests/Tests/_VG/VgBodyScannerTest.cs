using System.Linq;
using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Radiation;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Paper;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's body scanner: the occupant, format_occupant_data(), printing and the emagged X-ray limiter.
/// </summary>
[TestFixture]
[TestOf(typeof(VgBodyScannerSystem))]
public sealed class VgBodyScannerTest
{
    [Test]
    public async Task ScanReport()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid scanner = default;
        await server.WaitPost(() =>
        {
            scanner = entMan.SpawnEntity("VgBodyScannerUpgraded", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(scanner, false);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var scanners = entMan.System<VgBodyScannerSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);

            Assert.That(containers.Insert(human, containers.GetContainer(scanner, VgBodyScannerComponent.ContainerId)));
            Assert.That(scanners.Occupant(scanner), Is.EqualTo(human));

            var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 10);
            entMan.System<DamageableSystem>().TryChangeDamage(human, blunt.WithVgZone(VgLimbs.LeftArm), true);
            entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                .TryAddToBloodstream(human, new Solution("Coffee", FixedPoint2.New(5)));

            var report = scanners.Report(human, 3);
            var arm = report.Rows.Single(r => r.Organ == "left arm");
            Assert.Multiple(() =>
            {
                Assert.That(report.Header, Does.Contain("Health %: 90 (Conscious)"));
                Assert.That(report.Header, Does.Contain("-Brute Damage %: 10"));
                Assert.That(report.Header, Does.Contain("Blood Level: 100% (560 units)"));
                // An advanced scanner lists every chemical.
                Assert.That(report.Header, Does.Contain("units of</font> <font color='blue'>coffee"));
                Assert.That(arm.Brute, Is.EqualTo("10"));
                Assert.That(arm.Burn, Is.EqualTo("0"));
                // Not broken, open, infected or implanted ("Bleeding:" comes first when the wound bleeds).
                Assert.That(arm.Other, Does.EndWith("None:"));
            });

            Assert.That(scanners.Report(human, 1).Header, Does.Not.Contain("units of"));

            // vg13 print_diagnostic().
            var paper = scanners.PrintDiagnostic((scanner, entMan.GetComponent<VgBodyScannerComponent>(scanner)));
            Assert.That(paper, Is.Not.Null);
            Assert.That(entMan.GetComponent<PaperComponent>(paper!.Value).Content, Does.Contain("Occupant Statistics:"));

            scanners.GoOut((scanner, entMan.GetComponent<VgBodyScannerComponent>(scanner)));
            Assert.That(scanners.Occupant(scanner), Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmaggedIrradiates()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid human = default;

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var scanner = entMan.SpawnEntity("VgBodyScanner", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(scanner, false);
            entMan.GetComponent<VgBodyScannerComponent>(scanner).Emagged = true;
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);
            containers.Insert(human, containers.GetContainer(scanner, VgBodyScannerComponent.ContainerId));
        });

        // Once powered, the next process() (every 2 s).
        await server.WaitRunTicks(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<VgRadiationComponent>(human).Radiation, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }
}
