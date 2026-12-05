using System.Linq;
using Content.Shared._VG.Life;
using Content.Shared._VG.Status;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using Content.Shared.Speech;

namespace Content.IntegrationTests.Tests._VG;

[TestFixture]
[TestOf(typeof(VgStatusSystem))]
public sealed class VgStatusTest
{
    private static void LifeTick(IEntityManager entMan, EntityUid uid, int tick = 1)
    {
        var ev = new VgLifeTickEvent(tick);
        entMan.EventBus.RaiseLocalEvent(uid, ref ev);
    }

    [Test]
    public async Task StaminaBecomesHalloss()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.System<SharedStaminaSystem>().TakeStaminaDamage(human, 30);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<VgStatusComponent>(human).Halloss, Is.EqualTo(30).Within(0.01));
                Assert.That(entMan.GetComponent<StaminaComponent>(human).StaminaDamage, Is.EqualTo(0));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BatonStunsForTwentySeconds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var baton = entMan.SpawnEntity("Stunbaton", map.GridCoords);
            entMan.System<SharedStaminaSystem>().TakeStaminaDamage(human, 35, with: baton);

            var effects = entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
            var now = timing.CurTime;
            Assert.Multiple(() =>
            {
                Assert.That(effects.TryGetTime(human, SharedStunSystem.StunId, out var stun));
                Assert.That(stun.EndEffectTime!.Value - now, Is.EqualTo(TimeSpan.FromSeconds(20)).Within(TimeSpan.FromSeconds(0.1)));
                Assert.That(entMan.HasComponent<KnockedDownComponent>(human));
                // The baton doesn't add halloss in vg13.
                Assert.That(entMan.GetComponent<VgStatusComponent>(human).Halloss, Is.EqualTo(0));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TooMuchHallossKnocksOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var status = entMan.System<VgStatusSystem>();
            status.AdjustHalloss(human, 110);
            LifeTick(entMan, human);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().HasStatusEffect(human, Content.Shared.Bed.Sleep.SleepingSystem.StatusEffectForcedSleeping));
                // Set to 99, then 3 wears off while out cold.
                Assert.That(entMan.GetComponent<VgStatusComponent>(human).Halloss, Is.EqualTo(96).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PainBuildsShock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var comp = entMan.GetComponent<VgStatusComponent>(human);

            // 72 brute is 86 pain, over the 80 threshold. Dealt to the chest 9 at a time: a big untargeted hit lands on a
            // random limb that can come off with the damage, and 10 or more can reach an organ (vg13 take_damage()).
            var damage = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 9).WithVgZone("chest");
            for (var i = 0; i < 8; i++)
                entMan.System<DamageableSystem>().TryChangeDamage(human, damage, true);

            for (var i = 1; i <= 5; i++)
            {
                LifeTick(entMan, human, i);
            }

            Assert.That(comp.ShockStage, Is.EqualTo(5));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TaserElectrode()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var bullet = entMan.SpawnEntity("BulletTaser", map.GridCoords);
            var ev = new ProjectileHitEvent(new DamageSpecifier(), human);
            entMan.EventBus.RaiseLocalEvent(bullet, ref ev);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<StunnedComponent>(human));
                Assert.That(entMan.HasComponent<KnockedDownComponent>(human));
                Assert.That(entMan.GetComponent<VgStatusComponent>(human).Halloss, Is.EqualTo(10).Within(0.01));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EyeBlurryWearsOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var blindfolded = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var blinded = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var inventory = entMan.System<Content.Shared.Inventory.InventorySystem>();
            Assert.That(inventory.SpawnItemInSlot(blindfolded, "eyes", "ClothingEyesBlindfold", true, true));

            Assert.Multiple(() =>
            {
                // eye_blurry = max(eye_blurry, n) and min(eye_blurry + n, cap).
                status.Blur(human, 5);
                status.Blur(human, 2);
                Assert.That(status.GetBlur(human), Is.EqualTo(5));
                status.AdjustBlur(human, 10, 8);
                Assert.That(status.GetBlur(human), Is.EqualTo(8));

                // SS14's blur overlay shows it.
                Assert.That(entMan.TryGetComponent<Content.Shared.Eye.Blinding.Components.BlurryVisionComponent>(human, out var blur));
                Assert.That(blur!.Magnitude, Is.GreaterThan(0));

                LifeTick(entMan, human);
                Assert.That(status.GetBlur(human), Is.EqualTo(7), "one a tick");

                status.Blur(blindfolded, 8);
                LifeTick(entMan, blindfolded);
                Assert.That(status.GetBlur(blindfolded), Is.EqualTo(5), "three a tick under a blindfold");

                status.Blur(blinded, 8);
                status.Blind(blinded, 5);
                LifeTick(entMan, blinded);
                Assert.That(status.GetBlur(blinded), Is.EqualTo(8), "held while blind");

                status.AdjustBlur(human, -100);
                Assert.That(status.GetBlur(human), Is.Zero);
            });
        });

        // The overlay goes once the blur has.
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var human = entMan.EntityQuery<VgStatusComponent>().Select(c => c.Owner).First(u => entMan.System<VgStatusSystem>().GetBlur(u) == 0
                && !entMan.System<Content.Shared.Inventory.InventorySystem>().TryGetSlotEntity(u, "eyes", out _));
            Assert.That(entMan.HasComponent<Content.Shared.Eye.Blinding.Components.BlurryVisionComponent>(human), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlurringIsDrunkSpeech()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            status.AdjustHalloss(human, 50);
            var sober = status.GetPainLevel(human);

            status.Slur(human, 5);
            Assert.Multiple(() =>
            {
                Assert.That(status.IsSlurring(human));
                // vg13 shock: being drunk dulls the pain by 20.
                Assert.That(status.GetPainLevel(human), Is.EqualTo(sober - 20).Within(0.01f));
            });

            // max(slurring, n): a shorter slur doesn't cut a longer one short; it wears off a tick at a time.
            var comp = entMan.GetComponent<VgStatusComponent>(human);
            status.Slur(human, 1);
            Assert.That(comp.Slurring, Is.EqualTo(5));
            LifeTick(entMan, human);
            Assert.That(comp.Slurring, Is.EqualTo(4));

            // Speech comes out slurred.
            var accent = new Content.Shared.Speech.AccentGetEvent(human, "a very long sentence about the station and its many crew");
            entMan.EventBus.RaiseLocalEvent(human, ref accent);
            Assert.That(accent.Message, Is.Not.EqualTo("a very long sentence about the station and its many crew"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DizzinessAndConfusion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var grid = map.Grid.Owner;
        var plating = new Robust.Shared.Map.Tile(server.ResolveDependency<Robust.Shared.Map.ITileDefinitionManager>()["Plating"].TileId);

        EntityUid steady = default, confused = default;
        await server.WaitAssertion(() =>
        {
            var mapSys = entMan.System<Robust.Shared.GameObjects.SharedMapSystem>();
            // Wide enough that the confused walker's sideways steps stay on the floor (off it is zero-g space).
            for (var x = -12; x < 25; x++)
            for (var y = 0; y < 12; y++)
            {
                mapSys.SetTile(grid, map.Grid.Comp, new Robust.Shared.Maths.Vector2i(x, y), plating);
            }
            var gravity = entMan.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Inherent = true;
            gravity.Enabled = true;

            var status = entMan.System<VgStatusSystem>();
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);

            Assert.Multiple(() =>
            {
                // Dizziness: a human's four a Life() tick, sixteen lying down.
                status.Dizzy(human, 30);
                status.Dizzy(human, 3);
                Assert.That(status.GetDizziness(human), Is.EqualTo(30));
                LifeTick(entMan, human);
                Assert.That(status.GetDizziness(human), Is.EqualTo(26));
                entMan.System<Content.Shared.Standing.StandingStateSystem>().Down(human);
                LifeTick(entMan, human);
                Assert.That(status.GetDizziness(human), Is.EqualTo(10));

                // Confusion: one a Life() tick.
                status.Confuse(human, 3);
                LifeTick(entMan, human);
                Assert.That(status.GetConfused(human), Is.EqualTo(2));
            });

            // Two people walk north, one confused.
            steady = entMan.SpawnEntity("MobHuman", new Robust.Shared.Map.EntityCoordinates(grid, 1.5f, 1.5f));
            confused = entMan.SpawnEntity("MobHuman", new Robust.Shared.Map.EntityCoordinates(grid, 6.5f, 1.5f));
            status.Confuse(confused, 100);
            var mover = entMan.System<Content.Shared.Movement.Systems.SharedMoverController>();
            foreach (var mob in new[] { steady, confused })
            {
                mover.SetVelocityDirection((mob, entMan.GetComponent<Content.Shared.Movement.Components.InputMoverComponent>(mob)), Robust.Shared.Maths.Direction.North, 0, true);
            }
        });

        // Tile by tile, noting where the confused one has been.
        var confusedXs = new System.Collections.Generic.HashSet<float>();
        for (var i = 0; i < 20; i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitPost(() => confusedXs.Add(entMan.GetComponent<TransformComponent>(confused).LocalPosition.X));
        }

        await server.WaitAssertion(() =>
        {
            var steadyPos = entMan.GetComponent<TransformComponent>(steady).LocalPosition;
            var confusedPos = entMan.GetComponent<TransformComponent>(confused).LocalPosition;
            Assert.Multiple(() =>
            {
                Assert.That(steadyPos.Y, Is.GreaterThan(2.5f).And.LessThan(11), "walked north, not off the floor");
                Assert.That(steadyPos.X, Is.EqualTo(1.5f), "straight");
                // vg13 process_confused(): each step goes diagonally instead, a tile to one side or the other as well
                // as forwards.
                Assert.That(confusedXs, Has.Count.GreaterThan(1), "confused steps aren't straight");
                Assert.That(confusedPos.Y, Is.EqualTo(steadyPos.Y), "but still go forwards a tile each");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SleepAndShakingAwake()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var status = entMan.System<VgStatusSystem>();
            var effects = entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
            var sleeper = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var knockedOut = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var helper = entMan.SpawnEntity("MobHuman", map.GridCoords);

            Assert.Multiple(() =>
            {
                // vg13 sleeping: asleep, showing as SS14's forced sleep.
                status.Sleep(sleeper, 5);
                status.Paralyse(sleeper, 2);
                Assert.That(status.IsAsleep(sleeper));
                Assert.That(entMan.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>().HasStatusEffect(sleeper, Content.Shared.Bed.Sleep.SleepingSystem.StatusEffectForcedSleeping));

                // Shaking takes 10 ticks of sleep and 3 of paralysis: both gone.
                status.Shake(sleeper);
                Assert.That(status.IsAsleep(sleeper), Is.False, "shaken awake");
                // SS14 removes a status effect by queueing its entity for deletion.
                Assert.That(!effects.TryGetTime(sleeper, Content.Shared.Bed.Sleep.SleepingSystem.StatusEffectForcedSleeping, out var slept) ||
                    entMan.IsQueuedForDeletion(slept.EffectEnt), "no longer out cold");

                // Paralysis is kept apart from sleep: a long one outlasts a shake.
                status.Paralyse(knockedOut, 10);
                status.Sleep(knockedOut, 1);
                status.Shake(knockedOut);
                Assert.That(status.IsAsleep(knockedOut), Is.False);
                Assert.That(effects.TryGetTime(knockedOut, Content.Shared.Bed.Sleep.SleepingSystem.StatusEffectForcedSleeping, out var time) && time.EndEffectTime!.Value - server.Timing.CurTime > TimeSpan.FromSeconds(10),
                    "7 ticks of paralysis left");

                // The help intent shakes someone lying down.
                status.Sleep(sleeper, 5);
                entMan.System<Content.Shared._VG.Combat.VgCombatSystem>().SetIntent(helper, Content.Shared._VG.Combat.VgIntent.Help);
                Assert.That(entMan.System<Content.Shared._VG.Combat.VgCombatSystem>().TryUnarmed(helper, sleeper), "shook them");
                Assert.That(status.IsAsleep(sleeper), Is.False, "and woke them");
            });
        });

        await pair.CleanReturnAsync();
    }
}
