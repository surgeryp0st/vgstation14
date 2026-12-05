using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._VG.Combat;
using Content.Shared.Hands.EntitySystems;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 diona attack_hand() → scoop_up(): picking a nymph up on help intent, not on harm.</summary>
public sealed class VgNymphPickupTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task HelpIntentScoopsItUp()
    {
        await SpawnTarget("VgMobDionaNymph");
        var nymph = STarget!.Value;
        var hands = SEntMan.System<SharedHandsSystem>();

        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Harm));
        await RunTicks(5);
        await Interact();
        await RunTicks(5);
        Assert.That(hands.IsHolding(SPlayer, nymph), Is.False, "harm intent hits it");

        await Server.WaitPost(() => SEntMan.System<VgCombatSystem>().SetIntent(SPlayer, VgIntent.Help));
        await RunTicks(Pair.SecondsToTicks(1));
        await Interact();
        await RunTicks(5);
        Assert.That(hands.IsHolding(SPlayer, nymph), "help intent scoops it up");
    }
}
