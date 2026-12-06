// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Chat.Systems;
using Content.Server.Communications;
using Content.Shared.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Shared.Station.Systems;
using Content.Shared._VG.Life;
using Content.Shared._VG.Silicons;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction.Events;
using Content.Shared.Paper;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Server.Administration.Logs;
using Robust.Shared.Timing;

namespace Content.Server._VG.Silicons;

/// <summary>
/// vg13 loic_remote attack_self(): on the station, generate_ion_law(TRUE), the "Ion Storm - AI affected" alert,
/// a report at every powered communications console naming where the signal came from, and 15 minutes to recharge.
/// </summary>
public sealed partial class VgLoicRemoteSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private VgIonLawSystem _ionLaw = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MetaDataSystem _metaData = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgLoicRemoteComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgLoicRemoteComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // vg13 process(): update_icon() once the cooldown runs out.
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgLoicRemoteComponent, AppearanceComponent>();
        while (query.MoveNext(out var uid, out var remote, out var appearance))
        {
            var ready = now >= remote.ReadyAt;
            if (!_appearance.TryGetData<bool>(uid, VgLoicVisuals.Ready, out var shown, appearance) || shown != ready)
                _appearance.SetData(uid, VgLoicVisuals.Ready, ready, appearance);
        }
    }

    private void OnExamined(Entity<VgLoicRemoteComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.ReadyAt - _timing.CurTime;
        args.PushMarkup(left <= TimeSpan.Zero
            ? Loc.GetString("vg-loic-ready")
            : Loc.GetString("vg-loic-cooldown", ("time", left.ToString(@"m\:ss"))));
    }

    private void OnUseInHand(Entity<VgLoicRemoteComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;
        var now = _timing.CurTime;

        if (now < ent.Comp.ReadyAt)
        {
            _popup.PopupEntity(Loc.GetString("vg-loic-still-cooldown"), ent, user);
            return;
        }

        if (now > ent.Comp.ConfirmUntil)
        {
            ent.Comp.ConfirmUntil = now + ent.Comp.ConfirmWindow;
            _popup.PopupEntity(Loc.GetString("vg-loic-confirm"), ent, user);
            return;
        }
        ent.Comp.ConfirmUntil = TimeSpan.Zero;

        Fire(ent, user);
    }

    /// <summary>Fires the cannon. False if the remote isn't on a station.</summary>
    public bool Fire(Entity<VgLoicRemoteComponent> ent, EntityUid? user)
    {
        if (_station.GetOwningStation(ent) is not { } station)
        {
            if (user != null)
                _popup.PopupEntity(Loc.GetString("vg-loic-no-station"), ent, user.Value);
            return false;
        }

        var law = _ionLaw.IonStorm(station, syndicate: true);
        _chat.DispatchStationAnnouncement(station, Loc.GetString("vg-ion-alert-malicious"),
            Loc.GetString("vg-ion-alert-sender"), announcementSound: ent.Comp.AlertSound);
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Cooldown;

        if (user != null)
        {
            _popup.PopupEntity(Loc.GetString("vg-loic-fired", ("remote", ent.Owner)), ent, user.Value);
            _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(user.Value):player} generated an ion law using a LOIC remote: {law}");
        }

        PrintReports(ent);
        return true;
    }

    private void PrintReports(EntityUid remote)
    {
        var place = _navMap.GetNearestBeaconString(remote, onlyName: true);
        if (string.IsNullOrEmpty(place))
            place = Loc.GetString("vg-loic-report-unknown-place");
        var proto = Comp<VgLoicRemoteComponent>(remote).ReportPaper;
        var name = Loc.GetString("vg-loic-report-name", ("command", Loc.GetString("vg-loic-command")));
        var content = Loc.GetString("vg-loic-report",
            ("time", VgTime.WorldTimeText(_ticker.RoundDuration())),
            ("place", place));

        var query = EntityQueryEnumerator<CommunicationsConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var console, out _, out var xform))
        {
            if (!_power.IsPowered(console))
                continue;

            var paper = SpawnAtPosition(proto, xform.Coordinates);
            _metaData.SetEntityName(paper, name);
            _paper.SetContent(paper, content);
        }
    }

}
