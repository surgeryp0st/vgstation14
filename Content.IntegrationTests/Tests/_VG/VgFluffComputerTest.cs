#nullable enable
using Content.Server._VG.Machines;
using Content.Shared.Silicons.Laws.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 fluff computers (fluff.dm): the shuttle console denies access; the engine control is too old, telling
///     people its buttons do nothing and silicons that it has an unknown interface.
/// </summary>
[TestFixture]
public sealed class VgFluffComputerTest
{
    [Test]
    public async Task DenyMessages()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var map = await pair.CreateTestMap();
        var sys = entMan.System<VgFluffComputerSystem>();

        await server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var shuttle = entMan.SpawnEntity("VgFluffShuttleControl", coords);
            var engines = entMan.SpawnEntity("VgFluffShuttleEngines", coords);
            var human = entMan.SpawnEntity(null, coords);
            var silicon = entMan.SpawnEntity(null, coords);
            entMan.AddComponent<SiliconLawBoundComponent>(silicon);

            Ent(shuttle, out var s);
            Ent(engines, out var e);
            Assert.That(sys.DenyMessage(s, human), Is.EqualTo(loc.GetString("vg-fluff-computer-access-denied")));
            Assert.That(sys.DenyMessage(s, silicon), Is.EqualTo(loc.GetString("vg-fluff-computer-access-denied")));
            Assert.That(sys.DenyMessage(e, human), Is.EqualTo(loc.GetString("vg-fluff-computer-buttons")));
            Assert.That(sys.DenyMessage(e, silicon), Is.EqualTo(loc.GetString("vg-fluff-computer-unknown-interface")));
            Assert.That(entMan.GetComponent<MetaDataComponent>(engines).EntityName, Is.EqualTo("Engine Control"));

            entMan.DeleteEntity(shuttle);
            entMan.DeleteEntity(engines);
            entMan.DeleteEntity(human);
            entMan.DeleteEntity(silicon);
        });

        void Ent(EntityUid uid, out Entity<VgFluffComputerComponent> ent)
        {
            ent = (uid, entMan.GetComponent<VgFluffComputerComponent>(uid));
        }

        await pair.CleanReturnAsync();
    }
}
