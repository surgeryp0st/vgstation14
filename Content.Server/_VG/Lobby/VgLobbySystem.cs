using System.Linq;
using Content.Server.Afk;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Lobby;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Player;
using Robust.Shared.Utility;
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
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IServerPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private string? _splash;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VgLobbyRequestEvent>(OnRequest);
        SubscribeNetworkEvent<VgJobTableRequestEvent>(OnJobTableRequest);
        SubscribeLocalEvent<VgReadyChangedEvent>(OnReadyChanged);
        SubscribeLocalEvent<VgObservingEvent>(ev => Tell(ev.Session, "vg-lobby-teleporting"));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _splash = null);
    }

    private void OnRequest(VgLobbyRequestEvent ev, EntitySessionEventArgs args)
    {
        RaiseNetworkEvent(GetState(), args.SenderSession);
    }

    private void OnReadyChanged(VgReadyChangedEvent ev)
    {
        Tell(ev.Session, ev.Ready ? "vg-lobby-readied" : "vg-lobby-unreadied");
    }

    private void Tell(ICommonSession session, string key)
    {
        var line = VgChatFormat.Wrap(key);
        _chat.ChatMessageToOne(ChatChannel.Server, FormattedMessage.RemoveMarkupPermissive(line), line,
            EntityUid.Invalid, false, session.Channel);
    }

    private void OnJobTableRequest(VgJobTableRequestEvent ev, EntitySessionEventArgs args)
    {
        var jobs = ev.Prediction ? PredictManifest() : CountJobs();
        RaiseNetworkEvent(new VgJobTableEvent(ev.Prediction, jobs), args.SenderSession);
    }

    /// <summary>
    ///     vg13 predict_manifest(): the high preference jobs of everyone ready.
    /// </summary>
    public List<VgJobCount> PredictManifest()
    {
        var counts = new Dictionary<string, int>();
        if (_ticker.RunLevel != GameRunLevel.PreRoundLobby)
            return new List<VgJobCount>();

        foreach (var session in _player.Sessions)
        {
            if (!_ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status) ||
                status != PlayerGameStatus.ReadyToPlay ||
                !_preferences.TryGetCachedPreferences(session.UserId, out var preferences) ||
                preferences.SelectedCharacter is not HumanoidCharacterProfile profile)
            {
                continue;
            }

            foreach (var (job, priority) in profile.JobPriorities)
            {
                if (priority == JobPriority.High)
                    counts[job] = counts.GetValueOrDefault(job) + 1;
            }
        }

        return counts.Select(pair => new VgJobCount(pair.Key, pair.Value, 0)).ToList();
    }

    /// <summary>
    ///     vg13 LateChoices(): how many players hold each job, and how many of them are active.
    /// </summary>
    public List<VgJobCount> CountJobs()
    {
        var counts = new Dictionary<string, (int Held, int Active)>();
        foreach (var session in _player.Sessions)
        {
            if (!_minds.TryGetMind(session.UserId, out var mind) ||
                !_jobs.MindTryGetJobId(mind.Value, out var job) ||
                job is not { } id)
            {
                continue;
            }

            var (held, active) = counts.GetValueOrDefault(id);
            counts[id] = (held + 1, active + (_afk.IsAfk(session) ? 0 : 1));
        }

        return counts.Select(pair => new VgJobCount(pair.Key, pair.Value.Held, pair.Value.Active)).ToList();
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

/// <summary>
///     A player declared ready or took it back (raised from a <c>// VG</c> hook in the game ticker).
/// </summary>
public readonly record struct VgReadyChangedEvent(ICommonSession Session, bool Ready);

/// <summary>
///     A player is going to observe (raised from a <c>// VG</c> hook in the game ticker).
/// </summary>
public readonly record struct VgObservingEvent(ICommonSession Session);
