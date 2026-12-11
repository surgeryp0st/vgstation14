#nullable enable
using System.Linq;
using Content.Server._VG.VGUI;
using Content.Shared._VG.VGUI;
using Content.Shared.Disposal.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>SS14's disposal units in vg13's disposal bin window (disposalsbin.tmpl): the handle engages the flush.</summary>
[TestFixture]
public sealed class VgDisposalUiTest
{
    [Test]
    public async Task Handle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var unit = entMan.SpawnEntity("DisposalUnit", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(unit, false);
            var comp = entMan.GetComponent<DisposalUnitComponent>(unit);
            var vgui = entMan.System<VgUiSystem>();

            void Click(string action, params (string, string)[] args)
            {
                var ev = new VgUiActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(unit, ref ev);
            }

            Assert.That(vgui.GetData(unit, user).Get("flush").Truthy, Is.False);
            Click("handle", ("value", "1"));
            Assert.That(comp.Engaged, Is.True);
            Click("handle", ("value", "1"));
            Assert.That(comp.Engaged, Is.True, "engaging an engaged handle leaves it");
            Click("handle", ("value", "0"));
            Assert.That(comp.Engaged, Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
