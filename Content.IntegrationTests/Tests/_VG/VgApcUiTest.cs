#nullable enable
using System.Linq;
using Content.Server._VG.VGUI;
using Content.Server.Power.Components;
using Content.Shared._VG.Power;
using Content.Shared._VG.VGUI;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     SS14's APCs in vg13's APC window (apc.tmpl): locked for whoever lacks the access, and with it the breaker and the
///     vg13 channels work.
/// </summary>
[TestFixture]
public sealed class VgApcUiTest
{
    [Test]
    public async Task LockAndChannels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var apc = entMan.SpawnEntity("APCBasic", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var stranger = entMan.SpawnEntity(null, new EntityCoordinates(map.Grid, 0.5f, 0.5f));
            var vgui = entMan.System<VgUiSystem>();
            var comp = entMan.GetComponent<ApcComponent>(apc);

            var data = vgui.GetData(apc, stranger);
            Assert.That(data.Get("locked").Truthy, Is.True, "no engineering access");
            Assert.That(data.Get("powerChannels").Items, Has.Count.EqualTo(3));

            var ev = new VgUiActionEvent(stranger, "breaker", new());
            entMan.EventBus.RaiseLocalEvent(apc, ref ev);
            Assert.That(comp.MainBreakerEnabled, Is.True, "the breaker needs the access");

            var channel = new VgUiActionEvent(stranger, "channel", new() { ["channel"] = "lighting", ["mode"] = "off" });
            entMan.EventBus.RaiseLocalEvent(apc, ref channel);
            Assert.That(entMan.GetComponent<VgApcChannelsComponent>(apc).Lighting, Is.EqualTo(VgApcChannelState.AutoOn), "so do the channels");
        });

        await pair.CleanReturnAsync();
    }
}
