using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Combat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13 syringes (syringes.dm) on SS14's injector.</summary>
public sealed class VgSyringeTest : InteractionTest
{
    private FixedPoint2 Volume(NetEntity syringe)
    {
        var uid = ToServer(syringe);
        SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, SEntMan.GetComponent<InjectorComponent>(uid).SolutionName, out _, out var solution);
        return solution!.Volume;
    }

    /// <summary>vg13 syringestab(): on harm intent a syringe stabs, hurts the limb, squirts some in and breaks.</summary>
    [Test]
    public async Task HarmIntentStabsAndBreaksTheSyringe()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var target = SEntMan.GetEntity(Target!.Value);
        var syringe = await PlaceInHands("Syringe");
        await Server.WaitPost(() =>
        {
            var uid = ToServer(syringe);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(uid, SEntMan.GetComponent<InjectorComponent>(uid).SolutionName, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Water", 15, out _);
            SEntMan.EnsureComponent<VgIntentComponent>(SPlayer);
            SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm);
        });
        await RunTicks(1);
        var before = SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(target);

        await Interact();
        await RunTicks(5);

        Assert.That(SEntMan.GetComponent<VgSyringeComponent>(ToServer(syringe)).Broken, "the needle broke");
        Assert.That(SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetTotalDamage(target) - before, Is.GreaterThanOrEqualTo(FixedPoint2.New(3)), "3 brute to the limb");
        Assert.That(Volume(syringe), Is.LessThanOrEqualTo(FixedPoint2.New(13)), "at least 2 units went in");

        // A broken syringe does nothing more, on any intent.
        var left = Volume(syringe);
        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Help));
        await Interact();
        await RunTicks(Pair.SecondsToTicks(4));
        Assert.That(Volume(syringe), Is.EqualTo(left));
    }

    /// <summary>vg13 amount_per_transfer_from_this = 5: it draws 5 units a go from a beaker.</summary>
    [Test]
    public async Task DrawsFiveUnitsAtATime()
    {
        await SpawnTarget("Beaker");
        var beaker = SEntMan.GetEntity(Target!.Value);
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.TryGetRefillableSolution(beaker, out var soln, out _);
            solutions.TryAddReagent(soln!.Value, "Water", 30, out _);
        });
        var syringe = await PlaceInHands("Syringe");
        await Interact();
        await RunTicks(Pair.SecondsToTicks(1));
        Assert.That(Volume(syringe), Is.EqualTo(FixedPoint2.New(5)));
    }
}
