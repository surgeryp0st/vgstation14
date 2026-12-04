using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._VG.Botany.Hydroponics;
using Content.Server._VG.Botany.SeedMobs;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Botany.SeedMobs;
using Content.Shared._VG.Nutrition;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG.Botany;

/// <summary>vg13 seed_mobs.dm and the mobs it grows: the diona nymph, laughing clowns and walking mushrooms.</summary>
public sealed class VgSeedMobTest : InteractionTest
{
    private int Count(string id) =>
        SEntMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == id && !m.EntityDeleted);

    private async Task<Entity<VgHydroTrayComponent>> HarvestReady(string seed)
    {
        await SpawnTarget("VgHydroponicsTray");
        var uid = SEntMan.GetEntity(Target!.Value);
        var tray = SEntMan.GetComponent<VgHydroTrayComponent>(uid);
        await Server.WaitPost(() =>
        {
            var proto = ProtoMan.Index<VgSeedPrototype>(seed);
            SEntMan.System<VgHydroTraySystem>().Plant((uid, tray), proto.Seed, proto.ID);
            tray.Harvest = 1;
        });
        return (uid, tray);
    }

    [Test]
    public async Task ReplicaPodGrowsANymphForAGhost()
    {
        await AddAtmosphere();
        await HarvestReady("VgSeedDiona");
        await Interact();
        var nymph = SEntMan.EntityQuery<VgDionaNymphComponent>().Single().Owner;
        Assert.That(SEntMan.HasComponent<GhostRoleComponent>(nymph), "ghosts are asked to play it");
        Assert.That(SEntMan.HasComponent<GhostTakeoverAvailableComponent>(nymph));
        Assert.That(SEntMan.HasComponent<VgSeedMobTimerComponent>(nymph), Is.False, "a nymph waits for a player");
        Assert.That(Count("MobDionaNymph"), Is.Zero);
    }

    [Test]
    public async Task UnplayedClownExpiresLeavingSeeds()
    {
        await AddAtmosphere();
        await HarvestReady("VgSeedClown");
        await Interact();
        Assert.That(Count("VgMobClown"), Is.EqualTo(10), "laughing clowns yield 10");

        var clown = SEntMan.EntityQuery<VgSeedMobTimerComponent>().First().Owner;
        await Server.WaitPost(() =>
        {
            foreach (var timer in SEntMan.EntityQuery<VgSeedMobTimerComponent>())
                timer.DieAt = TimeSpan.Zero;
        });
        await RunTicks(2);
        Assert.That(SEntMan.System<MobStateSystem>().IsDead(clown));
        Assert.That(SEntMan.EntityQuery<VgSeedPacketComponent>().Count(), Is.EqualTo(Count("VgMobClown")), "each leaves a packet of its line");
    }

    [Test]
    public async Task NymphTendsTraysAndEvolves()
    {
        await AddAtmosphere();
        await SpawnTarget("VgHydroponicsTray");
        var trayUid = SEntMan.GetEntity(Target!.Value);
        var tray = SEntMan.GetComponent<VgHydroTrayComponent>(trayUid);
        var nymph = await Spawn("VgMobDionaNymph", PlayerCoords);
        var uid = SEntMan.GetEntity(nymph);
        var comp = SEntMan.GetComponent<VgDionaNymphComponent>(uid);

        tray.NutrientLevel = 10;
        tray.WeedLevel = 80;
        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(uid, new VgNymphFertilizeActionEvent());
            SEntMan.EventBus.RaiseLocalEvent(uid, new VgNymphEatWeedsActionEvent());
        });
        Assert.That(tray.NutrientLevel, Is.EqualTo(100f));
        Assert.That(tray.WeedLevel, Is.EqualTo(30f));

        // A blood sample from a crewman next to it.
        var donor = SEntMan.GetEntity(await Spawn("MobHuman", PlayerCoords));
        await Server.WaitPost(() =>
            SEntMan.EventBus.RaiseLocalEvent(uid, new VgNymphStealBloodActionEvent { Target = donor }));
        Assert.That(comp.Donors, Has.Count.EqualTo(1));

        // Not ready with one donor; five donors and 400 nutrition grow it into a Diona.
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(uid, new VgNymphEvolveActionEvent()));
        Assert.That(SEntMan.Deleted(uid), Is.False);
        await Server.WaitPost(() =>
        {
            comp.Donors.UnionWith(new[] { "a", "b", "c", "d" });
            var nutrition = SEntMan.System<VgNutritionSystem>();
            nutrition.AddNutrition(uid, 400 - nutrition.GetNutrition(uid));
            SEntMan.EventBus.RaiseLocalEvent(uid, new VgNymphEvolveActionEvent());
        });
        await RunTicks(1);
        Assert.That(SEntMan.Deleted(uid));
        Assert.That(Count("MobDiona"), Is.EqualTo(1));
    }
}
