#nullable enable
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Movement;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 hyperzine: ignores slowdown, motor mouth.</summary>
[TestFixture]
public sealed class VgHyperzineTest
{
    [Test]
    public async Task HyperzineIgnoresSlowdown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            entMan.RemoveComponent<VgBreathingComponent>(human);
            var speedSys = entMan.System<MovementSpeedModifierSystem>();
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(human);
            var movement = entMan.GetComponent<VgMovementComponent>(human);

            // Shoes on, so only the damage slows them.
            var shoes = entMan.SpawnEntity("ClothingShoesColorBlack", map.GridCoords);
            Assert.That(entMan.System<Content.Shared.Inventory.InventorySystem>().TryEquip(human, shoes, "shoes", silent: true, force: true));
            speedSys.RefreshMovementSpeedModifiers(human);
            var healthy = speed.CurrentSprintSpeed;

            var damage = new DamageSpecifier();
            damage.DamageDict["Brute"] = FixedPoint2.New(60);
            entMan.System<DamageableSystem>().TryChangeDamage(human, damage, true);
            speedSys.RefreshMovementSpeedModifiers(human);
            Assert.That(speed.CurrentSprintSpeed, Is.LessThan(healthy * 0.8f), "badly hurt: slowed");

            // The blood changing is enough: no Life() tick needed.
            var blood = entMan.System<Content.Shared.Body.Systems.BloodstreamSystem>();
            blood.TryAddToBloodstream(human, new Solution("hyperzine", FixedPoint2.New(5)));
            Assert.That(movement.Hyperzine, "the server noticed the hyperzine");
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(healthy).Within(0.01f), "hyperzine ignores slowdown");

            // Motor mouth.
            var accent = new AccentGetEvent(human, "hello there, friend; it is me - honk");
            entMan.EventBus.RaiseLocalEvent(human, ref accent);
            Assert.That(accent.Message, Is.EqualTo("hellotherefrienditismehonk"));

            // Gone from the blood, back to limping.
            var comp = entMan.GetComponent<BloodstreamComponent>(human);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            solutions.ResolveSolution(human, comp.BloodSolutionName, ref comp.BloodSolution, out _);
            solutions.RemoveReagent(comp.BloodSolution!.Value, "hyperzine", FixedPoint2.New(5));
            Assert.That(movement.Hyperzine, Is.False);
            Assert.That(speed.CurrentSprintSpeed, Is.LessThan(healthy * 0.8f));

            // Cocaine is a hyperzine; suxameth makes for a slow walk, unless on one.
            blood.TryAddToBloodstream(human, new Solution("suxameth", FixedPoint2.New(5)));
            Assert.That(movement.Suxameth);
            var sux = speed.CurrentSprintSpeed;
            blood.TryAddToBloodstream(human, new Solution("cocaine", FixedPoint2.New(5)));
            Assert.That(movement.Hyperzine);
            Assert.That(speed.CurrentSprintSpeed, Is.GreaterThan(sux * 2));
        });

        await pair.CleanReturnAsync();
    }
}
