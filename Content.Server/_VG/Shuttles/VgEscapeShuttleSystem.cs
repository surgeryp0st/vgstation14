// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Chat.Systems;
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
    [Dependency] private StationSystem _station = default!;
    [Dependency] private VgShuttleDockingSystem _docking = default!;

    /// <summary>vg13's <c>SHUTTLETRANSITTIME</c>.</summary>
    public const float TransitTime = 120f;

    private readonly Dictionary<EntityUid, VgShuttleDock> _docks = new();

    public override void Initialize()
    {
        base.Initialize();
        _cfg.OverrideDefault(CCVars.EmergencyShuttleMinTransitTime, TransitTime);
        _cfg.OverrideDefault(CCVars.EmergencyShuttleMaxTransitTime, TransitTime);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _docks.Clear());
        SubscribeLocalEvent<VgEscapeShuttleComponent, FTLCompletedEvent>(OnArrived);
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
        if (Transform(grid).MapUid is not { } map)
            return null;

        SetDoors(state, open: false);
        if (_docking.Undock(state, map, inPlace: true) is not { } shuttle)
            return null;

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

    /// <summary>vg13 opens all the shuttle's doors at Central Command.</summary>
    private void OnArrived(Entity<VgEscapeShuttleComponent> ent, ref FTLCompletedEvent args)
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
