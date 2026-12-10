// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Areas;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared.Station.Systems;
using Content.Shared._VG.Shuttles;
using Content.Shared.CCVar;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Shuttles.Components;
using Content.Shared.Tiles;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Server._VG.Shuttles;

/// <summary>
///     vg13's escape shuttle (<c>/datum/shuttle/escape</c>) as the station's emergency shuttle. SS14's round end keeps
///     calling, recalling and timing it; where SS14 would fly its shuttle to a docking airlock, vg13's docks into the
///     station at its dock (<see cref="VgShuttleDockingSystem"/>; the shuttle's own grid is gone while docked), doors open, and its tiles are the station's until it
///     leaves: then they lift off as a grid of their own, doors shut and bolted, and fly to Central Command, where the
///     doors open again.
/// </summary>
public sealed class VgEscapeShuttleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private MapSystem _mapSystem = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private EmergencyShuttleSystem _evac = default!;
    [Dependency] private Robust.Shared.Random.IRobustRandom _random = default!;

    private TimeSpan _nextPodComputers;
    private EntityUid? _transit;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private VgShuttleDockingSystem _docking = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>vg13's <c>SHUTTLETRANSITTIME</c>.</summary>
    public const float TransitTime = 120f;

    private readonly Dictionary<EntityUid, VgShuttleDock> _docks = new();

    public override void Initialize()
    {
        base.Initialize();
        _cfg.OverrideDefault(CCVars.EmergencyShuttleMinTransitTime, TransitTime);
        _cfg.OverrideDefault(CCVars.EmergencyShuttleMaxTransitTime, TransitTime);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _docks.Clear();
            _transit = null;
        });
        SubscribeLocalEvent<VgEscapeShuttleComponent, FTLCompletedEvent>(OnArrived);
        SubscribeLocalEvent<VgEscapePodComponent, FTLCompletedEvent>(OnPodArrived);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextPodComputers)
            return;
        _nextPodComputers = _timing.CurTime + TimeSpan.FromSeconds(1);

        // vg13's emergency_shuttle.online: called and not yet at Central Command.
        var online = _ticker.RunLevel == GameRunLevel.InRound && _roundEnd.IsRoundEndRequested();
        var query = EntityQueryEnumerator<VgPodComputerComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _appearance.SetData(uid, VgPodComputerVisuals.ShuttleOnline, online);
        }
    }

    /// <summary>Whether <paramref name="station"/>'s escape shuttle is docked into it now.</summary>
    public bool Docked(EntityUid station) => _docks.TryGetValue(station, out var dock) && dock.Docked;

    /// <summary>The escape shuttle's tiles on the station's grid while docked.</summary>
    public IReadOnlyCollection<Vector2i> DockedTiles(EntityUid station)
        => _docks.TryGetValue(station, out var dock) ? dock.Tiles.Keys : Array.Empty<Vector2i>();

    /// <summary>Where a docked tile of the station's is on the shuttle's own grid.</summary>
    public Vector2i? ShuttleTile(EntityUid station, Vector2i tile)
        => _docks.TryGetValue(station, out var dock) && dock.Tiles.TryGetValue(tile, out var own) ? own : null;

    /// <summary>The station's escape dock, if it has one.</summary>
    public EntityUid? Dock(EntityUid station)
    {
        var query = EntityQueryEnumerator<VgEscapeDockComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_station.GetOwningStation(uid) == station)
                return uid;
        }

        return null;
    }

    /// <summary>
    ///     Docks vg13's escape shuttle into the station, in place of SS14's FTL to a docking airlock. Null if the station
    ///     has no vg13 dock or its shuttle has no port, and SS14 docks it its own way.
    /// </summary>
    public EmergencyShuttleSystem.ShuttleDockResult? TryDock(EntityUid station, StationEmergencyShuttleComponent comp)
    {
        if (comp.EmergencyShuttle is not { } shuttle || TerminatingOrDeleted(shuttle) || Dock(station) is not { } dock)
            return null;
        if (_docking.Port(shuttle) == null)
            return null;

        var state = new VgShuttleDock();
        if (!_docking.MoveToDock(state, shuttle, dock))
            return null;

        // The shuttle's grid is now the station's: its tiles are what is aboard.
        _docks[station] = state;
        SetDoors(state, open: true);

        return new EmergencyShuttleSystem.ShuttleDockResult
        {
            Station = (station, comp),
            ResultType = EmergencyShuttleSystem.ShuttleDockResultType.PriorityDock,
            TargetGrid = state.Station,
        };
    }

    /// <summary>vg13's docked announcement, for a shuttle docked here. False leaves it to SS14.</summary>
    public bool Announce(EmergencyShuttleSystem.ShuttleDockResult result, float time)
    {
        if (!Docked(result.Station))
            return false;

        _chat.DispatchStationAnnouncement(result.Station,
            Loc.GetString("vg-escape-shuttle-docked", ("minutes", (int) MathF.Round(time / 60f))),
            Loc.GetString("vg-escape-shuttle-announcer"),
            playDefaultSound: false);
        _audio.PlayGlobal(result.Station.Comp.DockedAudio, Filter.Broadcast(), true);
        return true;
    }

    /// <summary>
    ///     vg13's transit phase: the docked shuttle's tiles lift off the station as a grid of their own, doors shut and
    ///     bolted, ready for SS14 to fly it to Central Command. Returns the new grid, the station's emergency shuttle now.
    /// </summary>
    public EntityUid? Undock(EntityUid station)
    {
        if (!_docks.TryGetValue(station, out var state) || state.Station is not { } grid)
            return null;

        // vg13 moves the shuttle to its transit dock at once; SS14's FTL then starts up there, off the z-level.
        var map = Transit();

        SetDoors(state, open: false);
        if (_docking.Undock(state, map, inPlace: true) is not { } shuttle)
            return null;

        var pods = LaunchPods(grid, map);
        if (TryComp<StationCentcommComponent>(station, out var centcomm) && centcomm.Entity is { } centcommGrid && !TerminatingOrDeleted(centcommGrid))
        {
            // SS14's staggered pod launch, as it does its own pods.
            foreach (var pod in pods)
            {
                _shuttles.FTLToDock(pod, Comp<ShuttleComponent>(pod), centcommGrid,
                    _shuttles.DefaultStartupTime + _random.NextFloat(0.05f, 0.75f), _evac.TransitTime);
            }
        }

        _docks.Remove(station);
        _meta.SetEntityName(shuttle, Loc.GetString("vg-escape-shuttle-name"));
        EnsureComp<ShuttleComponent>(shuttle);
        EnsureComp<EmergencyShuttleComponent>(shuttle);
        EnsureComp<ProtectedGridComponent>(shuttle);
        EnsureComp<PreventPilotComponent>(shuttle);
        EnsureComp<VgEscapeShuttleComponent>(shuttle);
        var gravity = EnsureComp<GravityComponent>(shuttle);
        gravity.Enabled = true;
        gravity.Inherent = true;
        Dirty(shuttle, gravity);
        return shuttle;
    }

    /// <summary>vg13's transit z-level for the escape shuttle and pods: an empty map they leave from.</summary>
    public EntityUid Transit()
    {
        if (_transit is { } existing && !TerminatingOrDeleted(existing))
            return existing;
        _transit = _mapSystem.CreateMap(out _);
        _meta.SetEntityName(_transit.Value, Loc.GetString("vg-escape-shuttle-transit"));
        return _transit.Value;
    }

    /// <summary>
    ///     vg13's <c>move_pod(pod, "transit")</c>: the station's escape pods (<c>/area/shuttle/escape_podN</c>) leave with
    ///     the shuttle, each lifted off as a grid of its own with whoever is in it, doors shut and bolted. SS14 then
    ///     launches them to Central Command (<see cref="EscapePodComponent"/>), where their doors open.
    /// </summary>
    public List<EntityUid> LaunchPods(EntityUid station, EntityUid map)
    {
        var pods = new List<EntityUid>();
        if (!TryComp<VgAreaMapComponent>(station, out var areas))
            return pods;

        var stationXform = Transform(station);
        foreach (var area in areas.Areas.ToList())
        {
            if (!area.Path.StartsWith("/area/shuttle/escape_pod"))
                continue;
            var tiles = _areas.TilesOf(areas, a => a == area);
            if (tiles.Count == 0)
                continue;

            // The pod's tiles are the station's: lifted off as they stand.
            var (pos, rot) = _transform.GetWorldPositionRotation(stationXform);
            var state = new VgShuttleDock
            {
                Station = station,
                WorldPosition = pos,
                WorldRotation = rot,
                Areas = (areas.Origin, areas.Width, areas.Areas, areas.Tiles),
            };
            foreach (var tile in tiles)
            {
                state.Tiles[tile] = tile;
            }

            SetDoors(state, open: false);
            if (_docking.Undock(state, map, inPlace: true) is not { } pod)
                continue;

            _meta.SetEntityName(pod, area.Name);
            EnsureComp<ShuttleComponent>(pod);
            EnsureComp<VgEscapePodComponent>(pod);
            EnsureComp<ProtectedGridComponent>(pod);
            EnsureComp<PreventPilotComponent>(pod);
            var gravity = EnsureComp<GravityComponent>(pod);
            gravity.Enabled = true;
            gravity.Inherent = true;
            Dirty(pod, gravity);
            pods.Add(pod);
        }

        return pods;
    }

    private void OnPodArrived(Entity<VgEscapePodComponent> ent, ref FTLCompletedEvent args)
    {
        OpenDoors(ent);
    }

    /// <summary>vg13 opens all the shuttle's doors at Central Command.</summary>
    private void OnArrived(Entity<VgEscapeShuttleComponent> ent, ref FTLCompletedEvent args)
    {
        OpenDoors(ent);
    }

    private void OpenDoors(EntityUid ent)
    {
        var children = Transform(ent).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<DoorComponent>(child, out var door))
                continue;
            if (TryComp<DoorBoltComponent>(child, out var bolts))
                _doors.SetBoltsDown((child, bolts), false);
            _doors.TryOpen(child, door);
        }
    }

    /// <summary>vg13's <c>open_all_doors()</c>, and on leaving its doors closed and locked.</summary>
    private void SetDoors(VgShuttleDock state, bool open)
    {
        if (state.Station is not { } grid)
            return;
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<DoorComponent>(child, out var door) || !_docking.OnShuttle(state, grid, child))
                continue;
            if (open)
            {
                _doors.TryOpen(child, door);
                continue;
            }

            _doors.TryClose(child, door);
            if (TryComp<DoorBoltComponent>(child, out var bolts))
                _doors.SetBoltsDown((child, bolts), true);
        }
    }
}
