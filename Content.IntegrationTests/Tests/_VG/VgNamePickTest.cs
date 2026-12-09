using System.Linq;
using Content.Server._VG.Jobs;
using Content.Shared.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Dataset;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13's clown and mime on spawning (<see cref="VgNamePickSystem"/>): the clown gets a clown name, both get the
///     "Pick a name" alert for a minute, and the mime's invisible wall and oath breaking are spells in the Spells menu.
/// </summary>
[TestFixture]
[TestOf(typeof(VgNamePickSystem))]
public sealed class VgNamePickTest
{
    [TestCase("  john   smith ", ExpectedResult = "John Smith")]
    [TestCase("o'neil-smith", ExpectedResult = "O'neil-smith")]
    [TestCase("R2D2", ExpectedResult = "RD")]
    [TestCase("a", ExpectedResult = null)]
    [TestCase("Wall", ExpectedResult = null)]
    [TestCase("<b>Bob</b>", ExpectedResult = null)]
    public string? RejectBadName(string input)
    {
        return VgNamePickSystem.RejectBadName(input);
    }

    [Test]
    public async Task ClownAndMimeSpawn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = server.ResolveDependency<IPlayerManager>().Sessions.First();

        EntityUid clown = default, mime = default;
        await server.WaitPost(() =>
        {
            var spawning = server.System<StationSpawningSystem>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            EntityUid Spawn(string job)
            {
                var mob = spawning.SpawnPlayerMob(map.GridCoords, job, profile, station: null);
                entMan.EventBus.RaiseEvent(EventSource.Local,
                    new PlayerSpawnCompleteEvent(mob, session, job, false, true, 0, EntityUid.Invalid, profile));
                return mob;
            }

            clown = Spawn("Clown");
            mime = Spawn("Mime");
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var alerts = server.System<AlertsSystem>();
            var names = server.ResolveDependency<IPrototypeManager>().Index<DatasetPrototype>("VgNamesClown").Values;
            Assert.That(names, Does.Contain(entMan.GetComponent<MetaDataComponent>(clown).EntityName), "a vg13 clown name");
            Assert.That(alerts.IsShowingAlert(clown, "VgNamePick"), "the clown can pick a name");
            Assert.That(alerts.IsShowingAlert(mime, "VgNamePick"), "so can the mime");

            var actions = server.System<SharedActionsSystem>().GetActions(mime)
                .Select(a => entMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID).ToList();
            Assert.That(actions, Does.Contain("VgActionMimeWall"), "the invisible wall spell");
            Assert.That(actions, Does.Contain("VgActionMimeOathbreak"), "and breaking the oath");
            Assert.That(actions, Does.Not.Contain("ActionMimeInvisibleWall"), "not SS14's wall action");
        });

        // vg13 name_pick timeout: a minute.
        var tickRate = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().TickRate;
        await server.WaitRunTicks(62 * tickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<AlertsSystem>().IsShowingAlert(mime, "VgNamePick"), Is.False, "the alert went");
        });

        await pair.CleanReturnAsync();
    }
}
