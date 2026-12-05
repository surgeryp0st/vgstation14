using System.Linq;
using Content.Server._VG.Medical;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's sleeper: putting people in, the panel's injections and their limits, the wake-up cycle, and soporific
///     rejuvenant healing only inside it.
/// </summary>
[TestFixture]
[TestOf(typeof(VgSleeperSystem))]
public sealed class VgSleeperTest
{
    [Test]
    public async Task InjectAndWake()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid sleeper = default;
        await server.WaitPost(() =>
        {
            sleeper = entMan.SpawnEntity("VgSleeper", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(sleeper, false);
        });
        await server.WaitRunTicks(2);

        EntityUid human = default;
        EntityUid doctor = default;
        await server.WaitAssertion(() =>
        {
            var sleepers = entMan.System<VgSleeperSystem>();
            var ent = (sleeper, entMan.GetComponent<VgSleeperComponent>(sleeper));
            doctor = entMan.SpawnEntity("MobHuman", map.GridCoords);
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);

            Assert.That(sleepers.PutMob(ent, human, doctor));
            Assert.That(sleepers.Occupant(sleeper), Is.EqualTo(human));

            // A basic sleeper has the tier 1 chemicals only.
            var state = sleepers.State(ent);
            Assert.That(state.Chemicals.Select(c => c.Id),
                Is.EqualTo(new[] { "inaprovaline", "stoxin2", "kelotane", "bicaridine", "dexalin" }));

            sleepers.InjectChemical(ent, doctor, human, "bicaridine", "Bicaridine", 20);
            Assert.That(sleepers.Amount(human, "bicaridine"), Is.EqualTo(20).Within(0.01));
            // The overdose prevention system: no more than 20 units.
            sleepers.InjectChemical(ent, doctor, human, "bicaridine", "Bicaridine", 5);
            Assert.That(sleepers.Amount(human, "bicaridine"), Is.EqualTo(20).Within(0.01));

            // In crit, only inaprovaline.
            var blunt = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 110);
            entMan.System<DamageableSystem>().TryChangeDamage(human, blunt.WithVgZone(VgLimbs.Chest), true);
            Assert.That(sleepers.State(ent).Chemicals.Where(c => c.Blocked).Select(c => c.Id),
                Is.EquivalentTo(new[] { "stoxin2", "kelotane", "bicaridine", "dexalin" }));

            var status = entMan.System<VgStatusSystem>();
            status.Sleep(human, 30);
            entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                .TryAddToBloodstream(human, new Solution("stoxin", FixedPoint2.New(10)));
            Assert.That(sleepers.WakeUp(ent, doctor));
        });

        // vg13 sleeptime for a basic sleeper: 6 seconds.
        await server.WaitRunTicks(pair.SecondsToTicks((6 * 30 + 10) / 30f));

        await server.WaitAssertion(() =>
        {
            var sleepers = entMan.System<VgSleeperSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.System<VgStatusSystem>().IsAsleep(human), Is.False);
                Assert.That(sleepers.Amount(human, "stoxin"), Is.EqualTo(0));
                // Auto-eject is on by default.
                Assert.That(sleepers.Occupant(sleeper), Is.Null);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UpgradedTiers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var sleeper = entMan.SpawnEntity("VgSleeperUpgraded", map.GridCoords);
            var comp = entMan.GetComponent<VgSleeperComponent>(sleeper);
            var ids = entMan.System<VgSleeperSystem>().Available(comp).Select(c => c.Id).ToList();
            Assert.Multiple(() =>
            {
                // vg13's advanced sleeper: a phasic scanning module and two pico-manipulators, T 9.
                Assert.That(comp.Tier, Is.EqualTo(9));
                Assert.That(ids, Has.Count.EqualTo(11));
                Assert.That(ids, Does.Contain("peptobismol"));
                Assert.That(ids, Does.Not.Contain("peridaxon"));
                Assert.That(VgSleeperSystem.SleepTime(comp.Tier), Is.EqualTo(TimeSpan.FromSeconds(2)));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoporificHealsOnlyInSleeper()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var sleepers = entMan.System<VgSleeperSystem>();
            var damageable = entMan.System<DamageableSystem>();
            var sleeper = entMan.SpawnEntity("VgSleeper", map.GridCoords);
            var ent = (sleeper, entMan.GetComponent<VgSleeperComponent>(sleeper));

            EntityUid Patient()
            {
                var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
                entMan.RemoveComponent<VgBreathingComponent>(human);
                var spec = new DamageSpecifier();
                spec.DamageDict["Toxin"] = 20;
                damageable.TryChangeDamage(human, spec, true);
                entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>()
                    .TryAddToBloodstream(human, new Solution("stoxin2", FixedPoint2.New(20)));
                return human;
            }

            void Ticks(EntityUid uid, int count)
            {
                for (var i = 1; i <= count; i++)
                {
                    var ev = new VgLifeTickEvent(i);
                    entMan.EventBus.RaiseLocalEvent(uid, ref ev);
                }
            }

            var inside = Patient();
            Assert.That(sleepers.PutMob(ent, inside, null));
            var outside = Patient();

            Ticks(inside, 12);
            Ticks(outside, 12);

            Assert.Multiple(() =>
            {
                Assert.That(damageable.GetAllDamage(inside).DamageDict["Toxin"].Float(), Is.LessThan(20));
                Assert.That(entMan.System<VgStatusSystem>().IsAsleep(inside));
                Assert.That(damageable.GetAllDamage(outside).DamageDict["Toxin"].Float(), Is.EqualTo(20).Within(0.01));
                // Out of the sleeper, the count drops back to 5 (stored after vg13's increment).
                Assert.That(entMan.GetComponent<VgMetabolismComponent>(outside).Ticks["stoxin2"], Is.EqualTo(6));
            });
        });

        await pair.CleanReturnAsync();
    }
}
