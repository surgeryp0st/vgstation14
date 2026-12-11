#nullable enable
using System.Linq;
using Content.Server._VG.VGUI;
using Content.Shared._VG.VGUI;
using Content.Shared.Atmos.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>SS14's gas tanks in vg13's tank window (tanks.tmpl): its release pressure buttons set SS14's.</summary>
[TestFixture]
public sealed class VgGasTankUiTest
{
    [Test]
    public async Task ReleasePressure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var tank = entMan.SpawnEntity("OxygenTankFilled", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var comp = entMan.GetComponent<GasTankComponent>(tank);
            var vgui = entMan.System<VgUiSystem>();
            var start = comp.ReleasePressure;

            void Click(string action, params (string, string)[] args)
            {
                var ev = new VgUiActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(tank, ref ev);
            }

            Assert.That(vgui.GetData(tank, user).Get("maskConnected").Truthy, Is.False, "nobody wears a mask");
            Click("dist_p", ("value", "10"));
            Assert.That(comp.ReleasePressure, Is.EqualTo(start + 10).Within(0.01f));
            Click("dist_p", ("value", "max"));
            Assert.That(comp.ReleasePressure, Is.EqualTo(comp.MaxReleasePressure));
            Click("dist_p", ("value", "reset"));
            Assert.That(comp.ReleasePressure, Is.EqualTo(start).Within(0.01f), "back to what it came with");
        });

        await pair.CleanReturnAsync();
    }
}
