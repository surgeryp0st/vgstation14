using System.Linq;
using Content.Server.GameTicking;
using Content.Shared._VG.Lobby;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Lobby;

/// <summary>
///     Picks the round's title screen (vg13 /turf/unsimulated/wall/splashscreen) and tells lobbies what vg13's
///     Status tab shows before the round.
/// </summary>
public sealed partial class VgLobbySystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private string? _splash;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VgLobbyRequestEvent>(OnRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _splash = null);
    }

    private void OnRequest(VgLobbyRequestEvent ev, EntitySessionEventArgs args)
    {
        RaiseNetworkEvent(GetState(), args.SenderSession);
    }

    public VgLobbyStateEvent GetState()
    {
        if (_splash == null)
        {
            var splashes = _proto.EnumeratePrototypes<VgSplashPrototype>().Select(p => p.ID).Order().ToList();
            if (splashes.Count > 0)
                _splash = _random.Pick(splashes);
        }

        var preset = _ticker.CurrentPreset ?? _ticker.Preset;
        var mode = preset == null ? string.Empty : Loc.GetString(preset.ModeTitle);

        var players = new List<VgLobbyPlayer>();
        if (_ticker.RunLevel == GameRunLevel.PreRoundLobby)
        {
            foreach (var session in _player.Sessions.OrderBy(s => s.Name))
            {
                var ready = _ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) &&
                            status == PlayerGameStatus.ReadyToPlay;
                players.Add(new VgLobbyPlayer(session.Name, ready));
            }
        }

        return new VgLobbyStateEvent(_splash, mode, players);
    }
}
