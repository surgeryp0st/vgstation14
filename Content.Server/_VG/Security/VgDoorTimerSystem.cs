using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Security;
using Content.Shared.Access.Systems;
using Content.Shared.DeviceLinking;
using Content.Shared.DeviceLinking.Events;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Lock;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Security;

/// <summary>
///     vg13 brig cell timers (brigdoors.dm). See <see cref="VgDoorTimerComponent"/>.
/// </summary>
public sealed partial class VgDoorTimerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private VgFlasherSystem _flasher = default!;

    /// <summary>vg13 SS_WAIT_FAST_OBJECTS.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(0.5);

    private static readonly ProtoId<SinkPortPrototype> AutoClosePort = "AutoClose";

    /// <summary>vg13 clamps the time to an hour.</summary>
    private const int MaxTime = 3600;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDoorTimerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgDoorTimerComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<VgDoorTimerComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<VgDoorTimerComponent, VgDoorTimerTimingMessage>(OnTiming);
        SubscribeLocalEvent<VgDoorTimerComponent, VgDoorTimerAdjustMessage>(OnAdjust);
        SubscribeLocalEvent<VgDoorTimerComponent, VgDoorTimerFlashMessage>(OnFlash);
    }

    /// <summary>
    ///     vg13 initialize(): find the brig doors, flashers and brig lockers with its id_tag; the doors start the shift
    ///     open. Runs a tick after map init, once everything on the map exists.
    /// </summary>
    private void OnMapInit(Entity<VgDoorTimerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime;
        Timer.Spawn(0, () =>
        {
            if (!TerminatingOrDeleted(ent))
                FindTargets(ent);
        });
    }

    public void FindTargets(Entity<VgDoorTimerComponent> ent)
    {
        ent.Comp.Doors.Clear();
        ent.Comp.StartOpen.Clear();
        ent.Comp.Flashers.Clear();
        ent.Comp.Lockers.Clear();

        var tag = ent.Comp.IdTag;
        if (tag != "")
        {
            // vg13's cell timers are named after their cell.
            _meta.SetEntityName(ent, tag);

            var tagged = EntityQueryEnumerator<VgIdTagComponent>();
            while (tagged.MoveNext(out var uid, out var idTag))
            {
                if (idTag.IdTag != tag)
                    continue;
                if (HasComp<DoorComponent>(uid))
                {
                    ent.Comp.Doors.Add(uid);
                    if (!OpenDoor(uid))
                        ent.Comp.StartOpen.Add(uid);
                }
                else if (HasComp<EntityStorageComponent>(uid))
                {
                    ent.Comp.Lockers.Add(uid);
                }
            }

            var flashers = EntityQueryEnumerator<VgFlasherComponent>();
            while (flashers.MoveNext(out var uid, out var flasher))
            {
                if (flasher.IdTag == tag)
                    ent.Comp.Flashers.Add(uid);
            }
        }

        ent.Comp.Broken = ent.Comp.Doors.Count + ent.Comp.Flashers.Count + ent.Comp.Lockers.Count == 0;
        UpdateScreen(ent);
    }

    private bool Working(Entity<VgDoorTimerComponent> ent)
    {
        return !ent.Comp.Broken && _power.IsPowered(ent.Owner);
    }

    private void OnPowerChanged(Entity<VgDoorTimerComponent> ent, ref PowerChangedEvent args)
    {
        UpdateScreen(ent);
    }

    private void OnUiOpened(Entity<VgDoorTimerComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUi(ent);
    }

    /// <summary>vg13 Topic(): brig access for everything.</summary>
    private bool Allowed(Entity<VgDoorTimerComponent> ent, EntityUid user)
    {
        if (_access.IsAllowed(user, ent))
            return true;
        _popup.PopupEntity(Loc.GetString("vg-door-timer-access-denied"), ent, user, PopupType.SmallCaution);
        return false;
    }

    private void OnTiming(Entity<VgDoorTimerComponent> ent, ref VgDoorTimerTimingMessage args)
    {
        if (!Allowed(ent, args.Actor))
            return;
        ent.Comp.Timing = args.Timing;
        AfterTopic(ent);
    }

    private void OnAdjust(Entity<VgDoorTimerComponent> ent, ref VgDoorTimerAdjustMessage args)
    {
        if (!Allowed(ent, args.Actor))
            return;
        ent.Comp.TimeLeft = Math.Clamp(MathF.Round(ent.Comp.TimeLeft + args.Seconds), 0, MaxTime);
        AfterTopic(ent);
    }

    private void OnFlash(Entity<VgDoorTimerComponent> ent, ref VgDoorTimerFlashMessage args)
    {
        if (!Allowed(ent, args.Actor))
            return;
        FlashCell(ent);
        AfterTopic(ent);
    }

    public void FlashCell(Entity<VgDoorTimerComponent> ent)
    {
        foreach (var uid in ent.Comp.Flashers)
        {
            if (TryComp<VgFlasherComponent>(uid, out var flasher))
                _flasher.Flash((uid, flasher));
        }
    }

    /// <summary>
    ///     The end of vg13's Topic(): a timing timer (re)starts, closing the doors. Stopping it opens nothing, as in vg13
    ///     (whatever its "Stop Timer and open door" link says): the door opens when a timer runs out.
    /// </summary>
    private void AfterTopic(Entity<VgDoorTimerComponent> ent)
    {
        if (ent.Comp.Timing)
            TimerStart(ent);
        UpdateScreen(ent);
        UpdateUi(ent);
    }

    /// <summary>vg13 timer_start(): close the doors, shut and lock the lockers.</summary>
    public bool TimerStart(Entity<VgDoorTimerComponent> ent)
    {
        if (!Working(ent))
            return false;

        foreach (var door in ent.Comp.Doors)
        {
            _door.TryClose(door);
        }

        foreach (var locker in ent.Comp.Lockers)
        {
            if (TryComp<EntityStorageComponent>(locker, out var storage) && storage.Open && !_storage.TryCloseStorage(locker))
                continue;
            _lock.Lock(locker, null);
        }

        return true;
    }

    /// <summary>vg13 timer_end(): open the doors, unlock the shut lockers, reset the time.</summary>
    public bool TimerEnd(Entity<VgDoorTimerComponent> ent)
    {
        if (!Working(ent))
            return false;

        foreach (var door in ent.Comp.Doors)
        {
            OpenDoor(door);
        }

        foreach (var locker in ent.Comp.Lockers)
        {
            if (TryComp<EntityStorageComponent>(locker, out var storage) && storage.Open)
                continue;
            _lock.Unlock(locker, null);
        }

        ent.Comp.TimeLeft = 0;
        UpdateScreen(ent);
        return true;
    }

    /// <summary>
    ///     vg13 windoors only shut themselves after being bumped open; one a timer opens stays open. SS14's close
    ///     themselves after any opening unless their AutoClose port is signalled first, as SS14's brig timer does.
    /// </summary>
    private bool OpenDoor(EntityUid door)
    {
        if (TryComp<DoorComponent>(door, out var comp) && comp.State is DoorState.Open or DoorState.Opening)
            return true;
        var autoClose = new SignalReceivedEvent(AutoClosePort, null);
        RaiseLocalEvent(door, ref autoClose);
        return _door.TryOpen(door);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<VgDoorTimerComponent>();
        while (query.MoveNext(out var uid, out var timer))
        {
            if (now < timer.NextTick)
                continue;
            timer.NextTick = now + Tick;

            var ent = (uid, timer);
            if (timer.StartOpen.Count > 0 && !timer.Timing)
                timer.StartOpen.RemoveAll(door => TerminatingOrDeleted(door) || OpenDoor(door));
            if (!timer.Timing || !Working(ent))
                continue;

            if (timer.TimeLeft <= 0)
            {
                TimerEnd(ent);
                timer.Timing = false;
                UpdateScreen(ent);
                UpdateUi(ent);
                continue;
            }

            timer.TimeLeft -= (float) Tick.TotalSeconds;
            UpdateScreen(ent);
            UpdateUi(ent);
        }
    }

    /// <summary>
    ///     vg13 update_icon(): blank without power, the blue screen when broken, the cell and time left while timing,
    ///     "SET TIME" otherwise.
    /// </summary>
    private void UpdateScreen(Entity<VgDoorTimerComponent> ent)
    {
        string screen;
        if (!_power.IsPowered(ent.Owner))
            screen = "";
        else if (ent.Comp.Broken)
            screen = "bsod";
        else if (ent.Comp.Timing)
        {
            var left = (int) ent.Comp.TimeLeft;
            screen = $"{ent.Comp.IdTag.ToUpperInvariant()}\n{left / 60 % 60:00}~{left % 60:00}";
        }
        else
            screen = "SET\nTIME";

        _appearance.SetData(ent, VgDoorTimerVisuals.Screen, screen);
    }

    private void UpdateUi(Entity<VgDoorTimerComponent> ent)
    {
        if (!_ui.IsUiOpen(ent.Owner, VgDoorTimerUiKey.Key))
            return;

        var now = _timing.CurTime;
        var charging = new List<bool>();
        foreach (var uid in ent.Comp.Flashers)
        {
            charging.Add(TryComp<VgFlasherComponent>(uid, out var flasher) &&
                         flasher.LastFlash is { } last && now < last + flasher.Cooldown);
        }

        _ui.SetUiState(ent.Owner, VgDoorTimerUiKey.Key,
            new VgDoorTimerState(ent.Comp.IdTag, ent.Comp.Timing, (int) ent.Comp.TimeLeft, charging));
    }
}
