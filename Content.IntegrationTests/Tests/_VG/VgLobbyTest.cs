#nullable enable
using System.Linq;
using Content.Client._VG.Lobby;
using Content.Client.Lobby;
using Content.Shared._VG.Lobby;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>vg13's lobby: the title screen, the New Player Options window and who's ready.</summary>
[TestFixture]
public sealed class VgLobbyTest
{
    [Test]
    public async Task LobbyShowsATitleScreenAndWhoIsReady()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            InLobby = true,
            DummyTicker = false,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;

        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true));
        // Headless clients draw no frames: refresh the view as a frame would, then let the answer arrive.
        async Task Refresh()
        {
            await pair.RunTicksSync(60);
            // The view asks once a second of real time, which ticks run faster than.
            await client.WaitPost(() => client.EntMan.System<VgLobbyClientSystem>().Request());
            await pair.RunTicksSync(60);
            await client.WaitPost(() => ((LobbyState) client.ResolveDependency<IStateManager>().CurrentState).Lobby!.VgView.Refresh());
        }

        await Refresh();

        await client.WaitAssertion(() =>
        {
            var lobby = client.ResolveDependency<IStateManager>().CurrentState as LobbyState;
            Assert.That(lobby?.Lobby, Is.Not.Null, "in the lobby");
            var view = lobby!.Lobby!.VgView;
            Assert.That(view.ReadyButton.Visible, "ready before the round");
            Assert.That(view.JoinButton.Visible, Is.False);
            Assert.That(view.ObserveButton.Disabled);

            var state = client.EntMan.System<VgLobbyClientSystem>().State;
            Assert.That(state, Is.Not.Null);
            Assert.That(state!.Splash, Is.Not.Null);
            Assert.That(state.Players, Has.Count.EqualTo(1));
            Assert.That(state.Players[0].Ready, Is.False);
        });

        await server.WaitPost(() => server.System<Content.Server.GameTicking.ServerGameTicker>().ToggleReadyAll(true));
        await Refresh();

        await client.WaitAssertion(() =>
        {
            var state = client.EntMan.System<VgLobbyClientSystem>().State;
            Assert.That(state!.Players.Single().Ready, "shown as playing once ready");
            var view = ((LobbyState) client.ResolveDependency<IStateManager>().CurrentState).Lobby!.VgView;
            Assert.That(view.ReadyButton.Text, Does.Contain("Cancel"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EveryTitleScreenHasItsFrames()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var splashes = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<VgSplashPrototype>().ToList();
        var resources = server.ResolveDependency<IResourceManager>();

        Assert.That(splashes, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            foreach (var splash in splashes)
            {
                var sheets = (splash.Delays.Count + VgSplashPrototype.FramesPerSheet - 1) / VgSplashPrototype.FramesPerSheet;
                Assert.That(splash.Sheets, Has.Count.EqualTo(sheets), splash.ID);
                foreach (var path in splash.Sheets)
                {
                    Assert.That(resources.ContentFileExists(path), $"{splash.ID}: {path}");
                }
            }
        });

        await pair.CleanReturnAsync();
    }
}
