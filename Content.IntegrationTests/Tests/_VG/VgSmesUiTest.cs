#nullable enable
using System.Linq;
using Content.Server._VG.VGUI;
using Content.Server.Power.Components;
using Content.Shared._VG.VGUI;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>SS14's SMES in vg13's SMES window (smes.tmpl): charge mode, levels and output switch set SS14's battery.</summary>
[TestFixture]
public sealed class VgSmesUiTest
{
    [Test]
    public async Task Controls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var smes = entMan.SpawnEntity("SMESBasic", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var net = entMan.GetComponent<PowerNetworkBatteryComponent>(smes);
            var limits = entMan.GetComponent<BatteryInterfaceComponent>(smes);
            var vgui = entMan.System<VgUiSystem>();

            void Click(string action, params (string, string)[] args)
            {
                var ev = new VgUiActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(smes, ref ev);
            }

            Assert.That(vgui.GetData(smes, user).Get("capacity").AsNumber(), Is.GreaterThan(0));
            Click("cmode", ("value", "off"));
            Assert.That(net.CanCharge, Is.False);
            Click("cmode", ("value", "auto"));
            Assert.That(net.CanCharge, Is.True);
            Assert.That(net.MaxChargeRate, Is.EqualTo(limits.MaxChargeRate));
            Click("output", ("value", "set"), ("level", "1"));
            Assert.That(net.MaxSupply, Is.EqualTo(limits.MinSupply), "kept within its limits");
            var online = net.CanDischarge;
            Click("online");
            Assert.That(net.CanDischarge, Is.EqualTo(!online));
        });

        await pair.CleanReturnAsync();
    }
}
