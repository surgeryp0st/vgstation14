using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Server._VG.VGUI;
using Content.Shared._VG.Doors;
using Content.Shared._VG.VGUI;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._VG.Doors;

/// <summary>
///     vg13 airlock controllers and airlock sensors: the airlock program of airlock_program.dm, with the radio
///     replaced by finding each door, vent and sensor by its id_tag. See <see cref="VgAirlockControllerComponent"/>.
/// </summary>
public sealed class VgAirlockControllerSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GasVentPumpSystem _vents = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private VgUiSystem _vgui = default!;
    [Dependency] private VgAccessControllerSystem _access = default!;

    private const float OneAtmosphere = Atmospherics.OneAtmosphere;

    /// <summary>vg13 machinery tick.</summary>
    private const float TickTime = 2f;

    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/_VG/Misc/click.ogg");
    private static readonly TimeSpan FlickTime = TimeSpan.FromSeconds(1);

    private float _sensorAccumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirlockControllerComponent, MapInitEvent>((uid, comp, _) => UpdateIcon((uid, comp)));
        SubscribeLocalEvent<VgAirlockControllerComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgAirlockControllerComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgAirlockSensorComponent, MapInitEvent>((uid, comp, _) => UpdateSensor((uid, comp)));
        SubscribeLocalEvent<VgAirlockSensorComponent, ActivateInWorldEvent>(OnSensorActivate);
    }

    #region Finding things by id_tag

    private EntityUid? Sensor(string tag)
    {
        if (tag.Length == 0)
            return null;
        var query = EntityQueryEnumerator<VgIdTagComponent, VgAirlockSensorComponent>();
        while (query.MoveNext(out var uid, out var idTag, out _))
        {
            if (idTag.IdTag == tag)
                return uid;
        }
        return null;
    }

    /// <summary>vg13 airlock_sensor: its tile's pressure to a tenth of a kPa.</summary>
    public float SensorPressure(EntityUid sensor)
    {
        var air = _atmos.GetContainingMixture(sensor, excite: false);
        return MathF.Round((air?.Pressure ?? 0f) * 10f) / 10f;
    }

    private IEnumerable<Entity<GasVentPumpComponent>> Pumps(string tag)
    {
        if (tag.Length == 0)
            yield break;
        var query = EntityQueryEnumerator<VgIdTagComponent, GasVentPumpComponent>();
        while (query.MoveNext(out var uid, out var idTag, out var vent))
        {
            if (idTag.IdTag == tag)
                yield return (uid, vent);
        }
    }

    #endregion

    #region Signals

    /// <summary>
    ///     A button's or sensor's command on vg13's airlock frequency (cycle, cycle_exterior, cycle_interior) to the
    ///     airlock controllers whose id_tag is <paramref name="masterTag"/>.
    /// </summary>
    public void Signal(string masterTag, string command)
    {
        var query = EntityQueryEnumerator<VgAirlockControllerComponent>();
        while (query.MoveNext(out var uid, out var controller))
        {
            if (controller.IdTag != masterTag)
                continue;
            var ent = (uid, controller);
            switch (command)
            {
                case "cycle_exterior":
                    Command(ent, "cycle_ext");
                    break;
                case "cycle_interior":
                    Command(ent, "cycle_int");
                    break;
                case "cycle":
                    // vg13's backwards-compatible cycle: to the outside if the inside's open.
                    var (interiorOpen, _) = _access.DoorStatus(_access.Door(controller.InteriorTag));
                    Command(ent, interiorOpen ? "cycle_ext" : "cycle_int");
                    break;
            }
        }
    }

    private void SignalPump(VgAirlockControllerComponent comp, bool power, bool? release = null, float? pressure = null)
    {
        foreach (var pump in Pumps(comp.PumpTag))
        {
            _vents.VgCommand(pump, pump.Comp, power, release, pressure);
        }
    }

    private void SignalDoor(string tag, string command)
    {
        _access.DoorCommand(_access.Door(tag), command);
    }

    /// <summary>
    ///     vg13 toggleDoor(): open or close (or toggle) a door, bolting it if secure; sends nothing to a door that's
    ///     already right.
    /// </summary>
    private void ToggleDoor(string tag, bool secure, string command)
    {
        var (open, locked) = _access.DoorStatus(_access.Door(tag));
        if (command == "toggle")
            command = open ? "close" : "open";

        string? doorCommand = null;
        switch (command)
        {
            case "close":
                if (secure)
                {
                    if (open)
                        doorCommand = "secure_close";
                    else if (!locked)
                        doorCommand = "lock";
                }
                else if (open)
                {
                    if (locked)
                        SignalDoor(tag, "unlock");
                    doorCommand = "close";
                }
                else if (locked)
                {
                    doorCommand = "unlock";
                }
                break;
            case "open":
                if (secure)
                {
                    if (!open)
                        doorCommand = "secure_open";
                    else if (!locked)
                        doorCommand = "lock";
                }
                else if (!open)
                {
                    if (locked)
                        SignalDoor(tag, "unlock");
                    doorCommand = "open";
                }
                else if (locked)
                {
                    doorCommand = "unlock";
                }
                break;
        }

        if (doorCommand != null)
            SignalDoor(tag, doorCommand);
    }

    /// <summary>vg13 cycleDoors().</summary>
    private void CycleDoors(VgAirlockControllerComponent comp, VgAirlockTarget target)
    {
        switch (target)
        {
            case VgAirlockTarget.OutOpen:
                ToggleDoor(comp.InteriorTag, comp.Secure, "close");
                ToggleDoor(comp.ExteriorTag, comp.Secure, "open");
                break;
            case VgAirlockTarget.InOpen:
                ToggleDoor(comp.ExteriorTag, comp.Secure, "close");
                ToggleDoor(comp.InteriorTag, comp.Secure, "open");
                break;
            case VgAirlockTarget.None:
                var command = comp.Secure ? "lock" : "unlock";
                SignalDoor(comp.ExteriorTag, command);
                SignalDoor(comp.InteriorTag, command);
                break;
        }
    }

    #endregion

    #region Program

    /// <summary>vg13 receive_user_command().</summary>
    public void Command(Entity<VgAirlockControllerComponent> ent, string command)
    {
        var comp = ent.Comp;
        switch (command)
        {
            case "cycle_ext":
                comp.State = VgAirlockState.Wait;
                comp.Target = VgAirlockTarget.OutOpen;
                break;
            case "cycle_int":
                comp.State = VgAirlockState.Wait;
                comp.Target = VgAirlockTarget.InOpen;
                break;
            case "cycle_ext_door":
                CycleDoors(comp, VgAirlockTarget.OutOpen);
                break;
            case "cycle_int_door":
                CycleDoors(comp, VgAirlockTarget.InOpen);
                break;
            case "abort":
                comp.State = VgAirlockState.Pressurize;
                comp.Target = VgAirlockTarget.None;
                comp.TargetPressure = OneAtmosphere;
                SignalPump(comp, true, true, comp.TargetPressure);
                Process(ent);
                break;
            case "force_ext":
                ToggleDoor(comp.ExteriorTag, comp.Secure, "toggle");
                break;
            case "force_int":
                ToggleDoor(comp.InteriorTag, comp.Secure, "toggle");
                break;
            case "purge":
                comp.Purge = !comp.Purge;
                if (comp.Purge)
                {
                    ToggleDoor(comp.ExteriorTag, true, "close");
                    ToggleDoor(comp.InteriorTag, true, "close");
                    comp.State = VgAirlockState.Depressurize;
                    comp.Target = VgAirlockTarget.None;
                    SignalPump(comp, true, false, 0f);
                }
                break;
            case "secure":
                comp.Secure = !comp.Secure;
                var doorCommand = comp.Secure ? "lock" : "unlock";
                SignalDoor(comp.InteriorTag, doorCommand);
                SignalDoor(comp.ExteriorTag, doorCommand);
                break;
        }
        UpdateIcon(ent);
        UpdateUi(ent);
    }

    /// <summary>The sensors report in (vg13 ignores a chamber sensor reading exactly zero).</summary>
    private void ReadSensors(VgAirlockControllerComponent comp)
    {
        if (Sensor(comp.ChamberSensorTag) is { } chamber && SensorPressure(chamber) is var p && p != 0f)
            comp.ChamberPressure = p;
        if (Sensor(comp.ExteriorSensorTag) is { } exterior)
            comp.ExternalPressure = SensorPressure(exterior);
        if (Sensor(comp.InteriorSensorTag) is { } interior)
            comp.InternalPressure = SensorPressure(interior);
    }

    /// <summary>vg13 embedded_program process().</summary>
    private void Process(Entity<VgAirlockControllerComponent> ent)
    {
        var comp = ent.Comp;
        if (comp.State == VgAirlockState.Wait && comp.Target != VgAirlockTarget.None)
        {
            comp.TargetPressure = comp.Target == VgAirlockTarget.InOpen ? comp.InternalPressure : comp.ExternalPressure;

            // Lock down the airlock before running the pumps.
            ToggleDoor(comp.ExteriorTag, true, "close");
            ToggleDoor(comp.InteriorTag, true, "close");

            var target = comp.Purge ? 0f : comp.TargetPressure;
            if (comp.ChamberPressure <= target)
            {
                comp.State = VgAirlockState.Pressurize;
                SignalPump(comp, true, true, target);
            }
            else
            {
                comp.State = VgAirlockState.Depressurize;
                SignalPump(comp, true, false, target);
            }

            // Vacuum: the pumps aim for 0, the cycle finishes at 5% of an atmosphere.
            if (comp.TargetPressure == 0f)
                comp.TargetPressure = OneAtmosphere * 0.05f;
        }

        switch (comp.State)
        {
            case VgAirlockState.Pressurize:
                if (comp.ChamberPressure >= comp.TargetPressure * 0.95f)
                {
                    CycleDoors(comp, comp.Target);
                    comp.State = VgAirlockState.Wait;
                    comp.Target = VgAirlockTarget.None;
                    SignalPump(comp, false); // vg13 stops pumps that aren't off: to one that is, it changes nothing
                }
                break;
            case VgAirlockState.Depressurize:
                if (comp.Purge)
                {
                    if (comp.ChamberPressure <= OneAtmosphere * 0.05f)
                    {
                        comp.State = VgAirlockState.Pressurize;
                        SignalPump(comp, true, true, comp.TargetPressure);
                    }
                }
                else if (comp.ChamberPressure <= comp.TargetPressure * 1.05f)
                {
                    CycleDoors(comp, comp.Target);
                    comp.State = VgAirlockState.Wait;
                    comp.Target = VgAirlockTarget.None;
                    SignalPump(comp, false); // vg13 stops pumps that aren't off: to one that is, it changes nothing
                }
                break;
        }

        // vg13 compares the state and target enums' raw values.
        comp.Processing = (int) comp.State != (int) comp.Target;
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<VgAirlockControllerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            comp.Accumulator += frameTime;
            if (comp.Accumulator < TickTime)
                continue;
            comp.Accumulator -= TickTime;
            ReadSensors(comp);
            Process((uid, comp));
            UpdateIcon((uid, comp));
            UpdateUi((uid, comp));
        }

        var now = _timing.CurTime;
        _sensorAccumulator += frameTime;
        var sensorTick = _sensorAccumulator >= TickTime;
        if (sensorTick)
            _sensorAccumulator -= TickTime;
        var sensors = EntityQueryEnumerator<VgAirlockSensorComponent>();
        while (sensors.MoveNext(out var uid, out var sensor))
        {
            if (sensor.FlickEnd is { } end && now >= end)
            {
                sensor.FlickEnd = null;
                UpdateSensor((uid, sensor));
            }
            else if (sensorTick && sensor.FlickEnd == null)
            {
                UpdateSensor((uid, sensor));
            }
        }
    }

    private void UpdateIcon(Entity<VgAirlockControllerComponent> ent)
    {
        _appearance.SetData(ent, VgAccessMachineVisuals.State,
            ent.Comp.Processing ? "airlock_control_process" : "airlock_control_standby");
    }

    /// <summary>vg13 airlock_sensor update_icon(): red under 0.8 atmospheres.</summary>
    private void UpdateSensor(Entity<VgAirlockSensorComponent> ent)
    {
        var alert = SensorPressure(ent) < OneAtmosphere * 0.8f;
        _appearance.SetData(ent, VgAccessMachineVisuals.State, alert ? "airlock_sensor_alert" : "airlock_sensor_standby");
    }

    private void UpdateUi(Entity<VgAirlockControllerComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 airlock program's ui_interact() data, with vg13's field names.</summary>
    private void OnVgUiData(Entity<VgAirlockControllerComponent> ent, ref VgUiDataEvent args)
    {
        var comp = ent.Comp;
        var (exteriorOpen, _) = _access.DoorStatus(_access.Door(comp.ExteriorTag));
        var (interiorOpen, _) = _access.DoorStatus(_access.Door(comp.InteriorTag));
        args.Data = new Dictionary<string, object>
        {
            ["chamber_pressure"] = (int) MathF.Round(comp.ChamberPressure),
            ["external_pressure"] = (int) MathF.Round(comp.ExternalPressure),
            ["internal_pressure"] = (int) MathF.Round(comp.InternalPressure),
            ["exterior_status"] = new Dictionary<string, object> { ["state"] = exteriorOpen ? "open" : "closed" },
            ["interior_status"] = new Dictionary<string, object> { ["state"] = interiorOpen ? "open" : "closed" },
            ["processing"] = comp.Processing,
            ["purge"] = comp.Purge,
            ["secure"] = comp.Secure,
        };
    }

    /// <summary>vg13 Topic(): the console's buttons, while it has power.</summary>
    private void OnVgUiAction(Entity<VgAirlockControllerComponent> ent, ref VgUiActionEvent args)
    {
        if (args.Action != "command" || !args.TryGetString("command", out var command) || !_power.IsPowered(ent.Owner))
            return;
        switch (command)
        {
            case "cycle_ext":
            case "cycle_int":
            case "force_ext":
            case "force_int":
            case "abort":
            case "secure":
                Command(ent, command);
                break;
            case "purge" when ent.Comp.Advanced:
                Command(ent, command);
                break;
        }
    }

    /// <summary>vg13 airlock_sensor attack_hand(): click, flick, and send its command to its master.</summary>
    private void OnSensorActivate(Entity<VgAirlockSensorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        Press(ent);
    }

    public void Press(Entity<VgAirlockSensorComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner))
            return;
        _audio.PlayPvs(ClickSound, ent, AudioParams.Default.WithVolume(-5f));
        _appearance.SetData(ent, VgAccessMachineVisuals.State, "airlock_sensor_cycle");
        ent.Comp.FlickEnd = _timing.CurTime + FlickTime;

        var access = EntityQueryEnumerator<VgAccessControllerComponent>();
        while (access.MoveNext(out var uid, out var controller))
        {
            if (controller.IdTag == ent.Comp.MasterTag && _power.IsPowered(uid))
                _access.Signal((uid, controller), ent.Comp.Command);
        }
        Signal(ent.Comp.MasterTag, ent.Comp.Command);
    }
}
