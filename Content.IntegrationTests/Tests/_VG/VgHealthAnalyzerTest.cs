using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Life;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 healthanalyze() and the pulse it reads.
/// </summary>
[TestFixture]
[TestOf(typeof(VgHealthAnalyzerSystem))]
public sealed class VgHealthAnalyzerTest
{
    [Test]
    public async Task AnalyzerReadout()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var analyzer = entMan.System<VgHealthAnalyzerSystem>();
            var doctor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var patient = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(patient);

            var healthy = analyzer.Analyze(null, doctor, patient, true, true, true)!;
            Assert.Multiple(() =>
            {
                Assert.That(healthy, Does.Contain("Overall Status: 100% Healthy"));
                Assert.That(healthy, Does.Contain("No limb damage detected."));
                Assert.That(healthy, Does.Contain("Blood Level Normal: 100% (560cl)"));
                Assert.That(healthy, Does.Contain("Subject's pulse: <font color='blue'>"));
                Assert.That(healthy, Does.Not.Contain("brain"));
            });

            var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 60);
            entMan.System<DamageableSystem>().TryChangeDamage(patient, blunt.WithVgZone(VgLimbs.Chest), true);

            var hurt = analyzer.Analyze(null, doctor, patient, true, true, true)!;
            Assert.Multiple(() =>
            {
                Assert.That(hurt, Does.Contain("Overall Status: 40% Healthy"));
                // Over 50 is bold.
                Assert.That(hurt, Does.Contain("<span class='red'><b>60</b></span>"));
                Assert.That(hurt, Does.Contain("<span class='red'>60</span>/<font color='#FFA500'>0</font>"));
                Assert.That(hurt, Does.Not.Contain("No limb damage detected."));
            });

            // Limb mode off: no localized damage.
            var brief = analyzer.Analyze(null, doctor, patient, false, true, true)!;
            Assert.That(brief, Does.Not.Contain("Localized Damage"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task Pulse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);
            var body = entMan.GetComponent<VgBodyComponent>(human);

            void Tick(int tick)
            {
                var ev = new VgLifeTickEvent(tick);
                entMan.EventBus.RaiseLocalEvent(human, ref ev);
            }

            Tick(5);
            Assert.That(body.Pulse, Is.EqualTo(VgPulse.Normal));

            // A tachycardic raises it a step, read only every fifth tick.
            entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                .TryAddToBloodstream(human, new Solution("Coffee", FixedPoint2.New(10)));
            Tick(6);
            Assert.That(body.Pulse, Is.EqualTo(VgPulse.Normal));
            Tick(10);
            Assert.That(body.Pulse, Is.EqualTo(VgPulse.Fast));

            var bpm = int.Parse(entMan.System<SharedVgBodySystem>().GetPulse(body, true));
            Assert.That(bpm, Is.InRange(90, 130));
        });

        await pair.CleanReturnAsync();
    }
}
