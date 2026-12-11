#nullable enable
using System.Linq;
using Content.Server._VG.Paperwork;
using Content.Server._VG.VGUI;
using Content.Shared._VG.VGUI;
using Content.Shared._VG.Paperwork;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 photocopier (photocopier.dm): a paper goes in, copies come out one every 1.5 s for a unit of toner each,
///     dark while there's toner to spare and grey when it runs low; an empty copier takes a new cartridge.
/// </summary>
[TestFixture]
public sealed class VgPhotocopierTest
{
    [Test]
    public async Task CopiesPaper()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid copier = default, paper = default, user = default;
        await server.WaitPost(() =>
        {
            copier = entMan.SpawnEntity("VgPhotocopier", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            paper = entMan.SpawnEntity("Paper", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(copier, false);
            entMan.System<PaperSystem>().SetContent(paper, "[color=red]top secret[/color] plans");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ev = new InteractUsingEvent(user, paper, copier, entMan.GetComponent<TransformComponent>(copier).Coordinates);
            entMan.EventBus.RaiseLocalEvent(copier, ev);
            Assert.That(ev.Handled, Is.True);
            var comp = entMan.GetComponent<VgPhotocopierComponent>(copier);
            comp.Toner = 5;
            comp.Copies = 2;

            // The window (photocopier.vgui): its data, then vg13's add link and the copy link.
            var data = entMan.System<VgUiSystem>().GetData(copier, user);
            Assert.That(data.Get("hasPaper").Truthy, Is.True);
            Assert.That(data.Get("copies").AsNumber(), Is.EqualTo(2));
            foreach (var action in new[] { "add", "copy" })
            {
                var click = new VgUiActionEvent(user, action, new());
                entMan.EventBus.RaiseLocalEvent(copier, ref click);
            }
            Assert.That(comp.Copies, Is.EqualTo(3));
        });

        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgPhotocopierComponent>(copier);
            Assert.That(comp.Toner, Is.EqualTo(2));
            var copies = new System.Collections.Generic.List<string>();
            var query = entMan.EntityQueryEnumerator<PaperComponent>();
            while (query.MoveNext(out var uid, out var p))
            {
                if (uid != paper)
                    copies.Add(p.Content);
            }
            Assert.That(copies, Has.Count.EqualTo(3));
            // Colours stripped; two dark copies, then a grey one once only three units are left.
            Assert.That(copies.Count(c => c == "[color=#101010]top secret plans[/color]"), Is.EqualTo(2));
            Assert.That(copies.Count(c => c == "[color=#808080]top secret plans[/color]"), Is.EqualTo(1));
        });

        // A cartridge only goes into an empty copier.
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgPhotocopierComponent>(copier);
            var toner = entMan.SpawnEntity("VgTonerCartridge", new EntityCoordinates(map.Grid, 0.5f, -0.5f));
            entMan.EventBus.RaiseLocalEvent(copier, new InteractUsingEvent(user, toner, copier, entMan.GetComponent<TransformComponent>(copier).Coordinates));
            Assert.That(comp.Toner, Is.EqualTo(2));
            comp.Toner = 0;
            entMan.EventBus.RaiseLocalEvent(copier, new InteractUsingEvent(user, toner, copier, entMan.GetComponent<TransformComponent>(copier).Coordinates));
            Assert.That(comp.Toner, Is.EqualTo(40));
        });

        await pair.CleanReturnAsync();
    }
}
