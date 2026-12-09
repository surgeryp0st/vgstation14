#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Combat;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Input;
using Content.Shared._VG.Movement;
using Content.Shared.Input;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's rest button and tackling, through real client input.</summary>
public sealed class VgRestTackleTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private bool Down(EntityUid uid) => SEntMan.System<StandingStateSystem>().IsDown(uid);

    [Test]
    public async Task RestLiesDownDropsAndGetsUp()
    {
        await AddAtmosphere();
        await PlaceInHands("Crowbar");
        await PressKey(ContentKeyFunctions.ToggleKnockdown);
        await RunTicks(5);
        Assert.Multiple(() =>
        {
            Assert.That(Down(SPlayer));
            Assert.That(SEntMan.HasComponent<VgRestingComponent>(SPlayer));
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null, "lying down drops what you hold");
        });

        // Nothing else stands a resting mob up.
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<StandingStateSystem>().Stand(SPlayer), Is.False));

        await RunTicks(10);
        await PressKey(ContentKeyFunctions.ToggleKnockdown);
        await RunTicks(5);
        Assert.Multiple(() =>
        {
            Assert.That(Down(SPlayer), Is.False);
            Assert.That(SEntMan.HasComponent<VgRestingComponent>(SPlayer), Is.False);
        });
    }

    private async Task Tackle()
    {
        await PressKey(VgKeyFunctions.VgIntentDisarm);
        await PressKey(VgKeyFunctions.VgThrowMode);
        await RunTicks(2);
        await PressKey(EngineKeyFunctions.Use, coordinates: TargetCoords, cursorEntity: Target);
        await RunTicks(60);
    }

    /// <summary>Brute only: a test mob breathing may take a little oxygen damage meanwhile.</summary>
    private float Damage(EntityUid uid) =>
        SEntMan.System<Content.Shared.Damage.Systems.DamageableSystem>().GetAllDamage(uid).DamageDict
            .TryGetValue("Brute", out var brute) ? brute.Float() : 0f;

    [Test]
    public async Task TackleIntoAWallHurts()
    {
        await AddAtmosphere();
        await SpawnTarget("WallSolid");
        // A pooled test map may have hurt the mob in vacuum before the air was added.
        var before = Damage(SPlayer);
        await Tackle();
        Assert.Multiple(() =>
        {
            Assert.That(Damage(SPlayer) - before, Is.InRange(5f, 15f));
            Assert.That(Down(SPlayer));
            Assert.That(SEntMan.GetComponent<VgIntentComponent>(SPlayer).ThrowMode, Is.False);
            Assert.That(SEntMan.HasComponent<VgTacklingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task TackleAMob()
    {
        await AddAtmosphere();
        await SpawnTarget("MobHuman");
        var tackles = SEntMan.System<VgTackleSystem>();
        Assert.Multiple(() =>
        {
            // vg13: 50, 20 off standing still, strength 1 (10), a human's 50; defense 50 + 10 + 50.
            Assert.That(tackles.TackleForce(SPlayer, false), Is.EqualTo(90f));
            Assert.That(tackles.TackleForce(SPlayer, true), Is.EqualTo(120f));
            Assert.That(tackles.TackleDefense(STarget!.Value, SPlayer), Is.EqualTo(110f));
            Assert.That(tackles.TackleRange(SPlayer), Is.EqualTo(2f));
        });
        // A pooled test map may have hurt the mob in vacuum before the air was added.
        var before = Damage(SPlayer);
        await Tackle();
        Assert.Multiple(() =>
        {
            // A mob is tackled, not bumped into: no 5-15 brute to the tackler.
            Assert.That(Damage(SPlayer), Is.EqualTo(before));
            Assert.That(SEntMan.HasComponent<VgTacklingComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task ThrowModeWithAnItemStillThrows()
    {
        await AddAtmosphere();
        await PlaceInHands("Crowbar");
        await PressKey(VgKeyFunctions.VgIntentDisarm);
        await PressKey(VgKeyFunctions.VgThrowMode);
        await RunTicks(2);
        await PressKey(EngineKeyFunctions.Use, coordinates: TargetCoords);
        await RunTicks(30);
        Assert.Multiple(() =>
        {
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null);
            Assert.That(Down(SPlayer), Is.False);
        });
    }
}
