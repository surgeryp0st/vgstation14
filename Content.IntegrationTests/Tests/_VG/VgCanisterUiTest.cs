#nullable enable
using System.Linq;
using Content.Server._VG.VGUI;
using Content.Shared._VG.VGUI;
using Content.Shared.Atmos.Piping.Unary.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     SS14's gas canisters in vg13's canister window (canister.tmpl): its data comes from SS14's canister, and its
///     buttons work SS14's valve and release pressure.
/// </summary>
[TestFixture]
public sealed class VgCanisterUiTest
{
    [Test]
    public async Task ValveAndPressure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var canister = entMan.SpawnEntity("AirCanister", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var user = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var comp = entMan.GetComponent<GasCanisterComponent>(canister);
            var vgui = entMan.System<VgUiSystem>();

            var data = vgui.GetData(canister, user);
            Assert.That(data.Get("tankPressure").AsNumber(), Is.GreaterThan(0), "a filled canister");
            Assert.That(data.Get("valveOpen").Truthy, Is.False);

            void Click(string action, params (string, string)[] args)
            {
                var ev = new VgUiActionEvent(user, action, args.ToDictionary(a => a.Item1, a => a.Item2));
                entMan.EventBus.RaiseLocalEvent(canister, ref ev);
            }

            var pressure = comp.ReleasePressure;
            Click("pressure_adj", ("value", "-10"));
            Assert.That(comp.ReleasePressure, Is.EqualTo(pressure - 10).Within(0.01f));
            Click("pressure_adj", ("value", "100000"));
            Assert.That(comp.ReleasePressure, Is.EqualTo(comp.MaxReleasePressure), "kept within its range");
            Click("toggle");
            Assert.That(comp.ReleaseValveOpen, Is.True);
            Assert.That(vgui.GetData(canister, user).Get("valveOpen").Truthy, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
