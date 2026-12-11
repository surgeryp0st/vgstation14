using System.Numerics;
using Content.Client.CrewManifest;
using Content.Client.GameTicking;
using Content.Client.Stylesheets;
using Content.Shared._VG.Lobby;
using Content.Shared.CCVar;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._VG.Lobby;

/// <summary>
///     vg13's lobby in the game area: the title screen with the "New Player Options" window
///     (code/modules/mob/new_player/new_player.dm new_player_panel_proc()) over it.
/// </summary>
public sealed partial class VgLobbyView : Control
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly TimeSpan RequestInterval = TimeSpan.FromSeconds(1);

    private readonly VgSplashControl _splash = new();
    private TimeSpan _nextRequest;

    public readonly Button SetupButton = Option("vg-lobby-setup-character");
    public readonly Button PredictButton = Option("vg-lobby-predict-manifest");
    public readonly Button ReadyButton = Option("vg-lobby-declare-ready");
    public readonly Button ManifestButton = Option("vg-lobby-view-manifest");
    public readonly Button JoinButton = Option("vg-lobby-join-game");
    public readonly Button ObserveButton = Option("vg-lobby-observe");

    /// <summary>
    ///     vg13's Status tab before the round; the lobby puts it above the chat.
    /// </summary>
    public readonly BoxContainer Status = new() { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6) };

    private readonly Label _mode = new();
    private readonly Label _time = new();
    private readonly Label _counts = new();
    private readonly Label _players = new();

    public VgLobbyView(Action openCharacterSetup)
    {
        IoCManager.InjectDependencies(this);
        HorizontalExpand = true;
        VerticalExpand = true;

        AddChild(_splash);

        var options = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(10), SeparationOverride = 6 };
        options.AddChild(new Label { Text = Loc.GetString("vg-lobby-options-title"), StyleClasses = { StyleClass.LabelHeading }, Align = Label.AlignMode.Center });
        options.AddChild(SetupButton);
        options.AddChild(PredictButton);
        options.AddChild(ReadyButton);
        options.AddChild(ManifestButton);
        options.AddChild(JoinButton);
        options.AddChild(ObserveButton);

        var window = new PanelContainer
        {
            StyleClasses = { "BackgroundPanel" },
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MinWidth = 210,
        };
        window.AddChild(options);
        AddChild(window);

        var scroll = new ScrollContainer { MinSize = new Vector2(0, 110), HScrollEnabled = false };
        scroll.AddChild(_players);
        Status.AddChild(_mode);
        Status.AddChild(_time);
        Status.AddChild(_counts);
        Status.AddChild(scroll);

        SetupButton.OnPressed += _ => openCharacterSetup();
        PredictButton.OnPressed += _ => new VgJobTableWindow(true).OpenCentered();
        ReadyButton.OnPressed += _ => SetReady(!Ticker.AreWeReady);
        JoinButton.OnPressed += _ => new VgJobTableWindow(false).OpenCentered();
        ObserveButton.OnPressed += _ =>
        {
            // vg13's Yes/No alert before observing (new_player.dm Topic "observe").
            var window = new Content.Client._VG.VGUI.VgUiWindow();
            window.OpenCentered();
            window.ShowLocal("observe_confirm", Loc.GetString("vg-lobby-observe-title"),
                Content.Shared._VG.VGUI.VgUiValue.Map(new Dictionary<string, Content.Shared._VG.VGUI.VgUiValue>()),
                new System.Numerics.Vector2(360, 140),
                (action, _) =>
                {
                    if (action == "yes")
                        IoCManager.Resolve<Robust.Client.Console.IClientConsoleHost>().ExecuteCommand("observe");
                });
        };
        ManifestButton.OnPressed += _ =>
        {
            foreach (var station in Ticker.StationNames.Keys)
            {
                _entities.System<CrewManifestSystem>().RequestCrewManifest(station);
            }
        };
    }

    private ClientGameTicker Ticker => _entities.System<ClientGameTicker>();

    private static Button Option(string text)
    {
        return new Button { Text = Loc.GetString(text), TextAlign = Label.AlignMode.Center };
    }

    private void SetReady(bool ready)
    {
        if (!Ticker.IsGameStarted)
            _console.ExecuteCommand($"toggleready {ready}");
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }

    /// <summary>
    ///     Brings the lobby up to date, asking the server for news every second.
    /// </summary>
    public void Refresh()
    {
        var system = _entities.System<VgLobbyClientSystem>();
        if (_timing.RealTime >= _nextRequest)
        {
            _nextRequest = _timing.RealTime + RequestInterval;
            system.Request();
        }

        Update(Ticker, system.State);
    }

    private void Update(ClientGameTicker ticker, VgLobbyStateEvent? state)
    {
        var started = ticker.IsGameStarted;

        // vg13 new_player_panel_proc(): ready before the round, join and the manifest during it.
        ReadyButton.Visible = !started;
        PredictButton.Visible = !started;
        ReadyButton.Text = Loc.GetString(ticker.AreWeReady ? "vg-lobby-cancel-ready" : "vg-lobby-declare-ready");
        JoinButton.Visible = started;
        JoinButton.Disabled = ticker.DisallowedLateJoin;
        ManifestButton.Visible = started && _cfg.GetCVar(CCVars.CrewManifestWithoutEntity);
        // SS14 only lets you observe once the round has started.
        ObserveButton.Disabled = !started;

        if (state?.Splash is { } splash && _splash.SplashId != splash && _proto.TryIndex<VgSplashPrototype>(splash, out var proto))
            _splash.SetSplash(proto);

        _mode.Text = Loc.GetString("vg-lobby-mode", ("mode", state?.Mode ?? string.Empty));
        _counts.Visible = !started;
        _players.Visible = !started;

        if (started)
        {
            var elapsed = _timing.CurTime - ticker.RoundStartTimeSpan;
            _time.Text = Loc.GetString("vg-lobby-round-time", ("time", $"{(int) elapsed.TotalHours:D2}:{elapsed.Minutes:D2}"));
            return;
        }

        var left = Math.Max(0, (int) (ticker.StartTime - _timing.CurTime).TotalSeconds);
        _time.Text = Loc.GetString("vg-lobby-time-to-start", ("time", ticker.Paused ? Loc.GetString("vg-lobby-delayed") : left.ToString()));

        var players = state?.Players ?? new List<VgLobbyPlayer>();
        var ready = 0;
        var lines = new List<string>(players.Count);
        foreach (var player in players)
        {
            if (player.Ready)
                ready++;

            lines.Add(player.Ready ? Loc.GetString("vg-lobby-player-playing", ("name", player.Name)) : player.Name);
        }

        _counts.Text = Loc.GetString("vg-lobby-counts", ("players", players.Count), ("ready", ready));
        _players.Text = string.Join('\n', lines);
    }
}
