using Content.Server._VG.VGUI;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Doors;
using Content.Shared._VG.Security;
using Content.Shared._VG.VGUI;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Doors;

/// <summary>vg13 access controllers and their buttons. See <see cref="VgAccessControllerComponent"/>.</summary>
public sealed partial class VgAccessControllerSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private VgAirlockControllerSystem _airlocks = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private VgUiSystem _vgui = default!;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/_VG/Misc/click.ogg");
    private static readonly SoundSpecifier DeniedSound = new SoundPathSpecifier("/Audio/Machines/buzz-two.ogg");
    private static readonly TimeSpan FlickTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BoltTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Doors closing under a secure_close, bolted once they're shut (or given up on if something holds them).</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _boltWhenShut = new();
    private readonly List<EntityUid> _done = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAccessControllerComponent, MapInitEvent>((uid, _, _) => UpdateIcon(uid));
        SubscribeLocalEvent<VgAccessControllerComponent, Content.Shared.Power.PowerChangedEvent>((uid, _, _) => UpdateIcon(uid));
        SubscribeLocalEvent<VgAccessControllerComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgAccessControllerComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgAccessButtonComponent, MapInitEvent>((uid, _, _) => SetButtonState(uid, "access_button_standby"));
        SubscribeLocalEvent<VgAccessButtonComponent, ActivateInWorldEvent>(OnButtonActivate);
    }

    private void UpdateIcon(EntityUid uid)
    {
        _appearance.SetData(uid, VgAccessMachineVisuals.State,
            _power.IsPowered(uid) ? "access_control_standby" : "access_control_off");
    }

    private void SetButtonState(EntityUid uid, string state)
    {
        _appearance.SetData(uid, VgAccessMachineVisuals.State, state);
    }

    /// <summary>The airlock with this vg13 id_tag, if any.</summary>
    public Entity<DoorComponent>? Door(string tag)
    {
        if (tag.Length == 0)
            return null;
        var query = EntityQueryEnumerator<VgIdTagComponent, DoorComponent>();
        while (query.MoveNext(out var uid, out var idTag, out var door))
        {
            if (idTag.IdTag == tag)
                return (uid, door);
        }
        return null;
    }

    public static bool IsOpen(Entity<DoorComponent>? door)
    {
        return door is { } d && d.Comp.State != DoorState.Closed;
    }

    private void UpdateUi(Entity<VgAccessControllerComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 access_controller ui_interact()'s data: each door's state and whether it's busy (never, here).</summary>
    private void OnVgUiData(Entity<VgAccessControllerComponent> ent, ref VgUiDataEvent args)
    {
        static Dictionary<string, object> Status(Entity<DoorComponent>? door) =>
            new() { ["state"] = IsOpen(door) ? "open" : "closed" };

        args.Data = new Dictionary<string, object>
        {
            ["exterior_status"] = Status(Door(ent.Comp.ExteriorTag)),
            ["interior_status"] = Status(Door(ent.Comp.InteriorTag)),
            ["processing"] = false,
        };
    }

    /// <summary>vg13 access_controller Topic(): forcing a door shut only while the other one's shut.</summary>
    private void OnVgUiAction(Entity<VgAccessControllerComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action != "command" || !args.TryGetString("command", out var command) || !_power.IsPowered(ent.Owner))
            return;
        switch (command)
        {
            case "cycle_ext_door":
            case "cycle_int_door":
                Command(ent, command);
                break;
            case "force_ext" when !IsOpen(Door(ent.Comp.InteriorTag)):
            case "force_int" when !IsOpen(Door(ent.Comp.ExteriorTag)):
                Command(ent, command);
                break;
        }
    }

    /// <summary>vg13 receive_user_command() for an access controller.</summary>
    public void Command(Entity<VgAccessControllerComponent> ent, string command)
    {
        var exterior = Door(ent.Comp.ExteriorTag);
        var interior = Door(ent.Comp.InteriorTag);
        switch (command)
        {
            case "cycle_ext_door":
                Toggle(interior, "close");
                Toggle(exterior, "open");
                break;
            case "cycle_int_door":
                Toggle(exterior, "close");
                Toggle(interior, "open");
                break;
            case "force_ext":
                Toggle(exterior, "toggle");
                break;
            case "force_int":
                Toggle(interior, "toggle");
                break;
        }
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 toggleDoor() with the secure flag, and the airlock's secure_open / secure_close: unbolt, open or close,
    ///     bolt; an already right door just gets bolted.
    /// </summary>
    private void Toggle(Entity<DoorComponent>? maybeDoor, string command)
    {
        if (maybeDoor is not { } door)
            return;
        if (command == "toggle")
            command = IsOpen(door) ? "close" : "open";
        DoorCommand(door, command == "open" ? "secure_open" : "secure_close");
    }

    /// <summary>
    ///     vg13 airlock receive_signal() (airlock_control.dm): open, close, lock, unlock, secure_open, secure_close.
    ///     Opening and closing are forced, power or not; the secure ones unbolt, move the door and bolt it again.
    /// </summary>
    public void DoorCommand(Entity<DoorComponent>? maybeDoor, string command)
    {
        if (maybeDoor is not { } door)
            return;
        TryComp<DoorBoltComponent>(door, out var bolts);
        var open = IsOpen(door);
        switch (command)
        {
            case "open":
                if (!open)
                    _doors.StartOpening(door, door.Comp); // vg13 open(1)
                break;
            case "close":
                if (open)
                    _doors.StartClosing(door, door.Comp); // vg13 close(1): forced, power or not
                break;
            case "lock":
            case "unlock":
                if (bolts != null)
                    _doors.SetBoltsDown((door, bolts), command == "lock");
                break;
            case "secure_open":
            case "secure_close":
                var wantOpen = command == "secure_open";
                if (open != wantOpen)
                {
                    if (bolts != null)
                        _doors.SetBoltsDown((door, bolts), false);
                    if (wantOpen)
                        _doors.StartOpening(door, door.Comp);
                    else
                        _doors.StartClosing(door, door.Comp);
                }
                if (bolts == null)
                    break;
                if (wantOpen || !open)
                    _doors.SetBoltsDown((door, bolts), true);
                else
                    _boltWhenShut[door] = _timing.CurTime + BoltTimeout; // SS14 won't finish closing a bolted door
                break;
        }
    }

    /// <summary>vg13 door status for an airlock program: whether it's open, and whether it's bolted.</summary>
    public (bool Open, bool Locked) DoorStatus(Entity<DoorComponent>? door)
    {
        if (door is not { } d)
            return (false, true); // vg13 assumes closed and locked until the door reports in
        return (IsOpen(d), TryComp<DoorBoltComponent>(d, out var bolts) && bolts.BoltsDown);
    }

    /// <summary>vg13 access_button attack_hand().</summary>
    private void OnButtonActivate(Entity<VgAccessButtonComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        Press(ent, args.User);
    }

    public void Press(Entity<VgAccessButtonComponent> ent, EntityUid user)
    {
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        if (!_access.IsAllowed(user, ent))
        {
            _popup.PopupEntity(Loc.GetString("vg-access-button-denied"), ent, user);
            _audio.PlayPvs(DeniedSound, ent, AudioParams.Default.WithVolume(-8f));
            return;
        }

        var query = EntityQueryEnumerator<VgAccessControllerComponent>();
        while (query.MoveNext(out var uid, out var controller))
        {
            if (controller.IdTag != ent.Comp.MasterTag || !_power.IsPowered(uid))
                continue;
            Signal((uid, controller), ent.Comp.Command);
        }
        _airlocks.Signal(ent.Comp.MasterTag, ent.Comp.Command);

        SetButtonState(ent, "access_button_cycle");
        ent.Comp.FlickEnd = _timing.CurTime + FlickTime;
    }

    /// <summary>vg13 airlock program receive_signal() for an access controller: a button's or sensor's command.</summary>
    public void Signal(Entity<VgAccessControllerComponent> controller, string command)
    {
        switch (command)
        {
            case "cycle_exterior":
                Command(controller, "cycle_ext_door");
                break;
            case "cycle_interior":
                Command(controller, "cycle_int_door");
                break;
            case "cycle":
                // vg13's backwards-compatible cycle: to the outside if the inside's open.
                Command(controller, IsOpen(Door(controller.Comp.InteriorTag)) ? "cycle_ext_door" : "cycle_int_door");
                break;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        foreach (var (uid, until) in _boltWhenShut)
        {
            if (!TryComp<DoorComponent>(uid, out var door) || !TryComp<DoorBoltComponent>(uid, out var bolts))
            {
                _done.Add(uid);
                continue;
            }
            if (door.State == DoorState.Closed)
            {
                _doors.SetBoltsDown((uid, bolts), true);
                _done.Add(uid);
            }
            else if (now > until)
            {
                _done.Add(uid);
            }
        }
        foreach (var uid in _done)
        {
            _boltWhenShut.Remove(uid);
        }
        _done.Clear();

        var query = EntityQueryEnumerator<VgAccessButtonComponent>();
        while (query.MoveNext(out var uid, out var button))
        {
            if (button.FlickEnd is not { } end || now < end)
                continue;
            button.FlickEnd = null;
            SetButtonState(uid, "access_button_standby");
        }
    }
}

