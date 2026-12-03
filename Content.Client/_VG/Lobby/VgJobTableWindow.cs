using System.Linq;
using System.Numerics;
using Content.Client.GameTicking;
using Content.Client.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared._VG.Lobby;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.Console;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Lobby;

/// <summary>
///     vg13's late join window ("latechoices") and its Manifest Prediction.
/// </summary>
public sealed partial class VgJobTableWindow : DefaultWindow
{
    [Dependency] private IClientConsoleHost _console = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private JobRequirementsManager _requirements = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly bool _prediction;

    public readonly VgJobTable Table = new();

    public VgJobTableWindow(bool prediction)
    {
        IoCManager.InjectDependencies(this);
        _prediction = prediction;
        Title = Loc.GetString(prediction ? "vg-lobby-prediction-title" : "vg-lobby-latejoin-title");
        MinSize = SetSize = new Vector2(380, prediction ? 420 : 640);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        if (!prediction)
        {
            var elapsed = _timing.CurTime - _entities.System<ClientGameTicker>().RoundStartTimeSpan;
            body.AddChild(new Label
            {
                Text = Loc.GetString("vg-lobby-shift-duration", ("time", $"{(int) elapsed.TotalHours:D2}:{elapsed.Minutes:D2}")),
                Align = Label.AlignMode.Center,
            });
            body.AddChild(new Label { Text = Loc.GetString("vg-lobby-open-positions"), Align = Label.AlignMode.Center });
        }

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(Table);
        body.AddChild(scroll);
        ContentsContainer.AddChild(body);
    }

    protected override void Opened()
    {
        base.Opened();

        var system = _entities.System<VgLobbyClientSystem>();
        system.JobTableReceived += OnTable;
        system.RequestJobTable(_prediction);
    }

    public override void Close()
    {
        _entities.System<VgLobbyClientSystem>().JobTableReceived -= OnTable;
        base.Close();
    }

    private void OnTable(VgJobTableEvent ev)
    {
        if (ev.Prediction != _prediction)
            return;

        var entries = _prediction ? Prediction(ev.Jobs) : OpenPositions(ev.Jobs);
        var columns = _prediction
            ? new[] { "vg-lobby-rank", "vg-lobby-quantity" }
            : new[] { "vg-lobby-rank", "vg-lobby-quantity", "vg-lobby-active" };
        Table.Fill(_prototypes, columns.Select(c => Loc.GetString(c)).ToArray(), entries);
    }

    private List<VgJobTable.Entry> Prediction(List<VgJobCount> counts)
    {
        var entries = new List<VgJobTable.Entry>();
        foreach (var count in counts)
        {
            if (_prototypes.TryIndex<JobPrototype>(count.Job, out var job))
                entries.Add(new VgJobTable.Entry(job, new[] { count.Quantity.ToString() }, null, false));
        }

        return entries;
    }

    /// <summary>
    ///     Every job with a slot free; one this character can't take is greyed out, as vg13 strikes it through.
    /// </summary>
    private List<VgJobTable.Entry> OpenPositions(List<VgJobCount> counts)
    {
        var entries = new List<VgJobTable.Entry>();
        var ticker = _entities.System<ClientGameTicker>();
        var profile = _preferences.Preferences?.SelectedCharacter as HumanoidCharacterProfile;
        var held = counts.ToDictionary(c => c.Job);

        foreach (var (station, jobs) in ticker.JobsAvailable)
        {
            foreach (var (id, slots) in jobs)
            {
                if (slots == 0 || !_prototypes.TryIndex(id, out var job))
                    continue;

                var count = held.GetValueOrDefault(job.ID);
                var allowed = _requirements.IsAllowed(job, profile, out _);
                entries.Add(new VgJobTable.Entry(job,
                    new[] { count.Quantity.ToString(), count.Active.ToString() },
                    () =>
                    {
                        _console.ExecuteCommand($"joingame {CommandParsing.Escape(job.ID)} {station}");
                        Close();
                    },
                    !allowed || ticker.DisallowedLateJoin));
            }
        }

        return entries;
    }
}
