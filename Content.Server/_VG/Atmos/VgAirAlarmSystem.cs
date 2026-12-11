// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Linq;
using Content.Server._VG.Areas;
using Content.Server._VG.NanoUI;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>vg13's air alarm (alarm.dm, areas.dm updateDangerLevel). See <see cref="VgAirAlarmComponent"/>.</summary>
public sealed class VgAirAlarmSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private VgAreaSystem _areas = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    public const int ModeScrubbing = 1, ModeReplacement = 2, ModePanic = 3, ModeCycle = 4, ModeFill = 5, ModeFire = 6, ModeOff = 7;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);

    /// <summary>vg13 MAX_ENERGY_CHANGE: joules a tick its heat pump moves.</summary>
    private const float MaxEnergyChange = 10000f;
    private const float MinTemperature = Atmospherics.T0C - 40, MaxTemperature = Atmospherics.T0C + 90;
    private const float MinTargetTemperature = Atmospherics.T0C - 200, MaxTargetTemperature = Atmospherics.T0C + 300;
    /// <summary>vg13 remove_volume(0.25 * CELL_VOLUME): the share of its tile's air it heats or cools.</summary>
    private const float RegulatedVolume = 0.25f * Atmospherics.CellVolume;
    /// <summary>Alarms on a map without vg13 areas run the vents and scrubbers this close on their grid.</summary>
    private const float NoAreaRange = 7f;

    private static readonly SoundPathSpecifier WarnSound = new("/Audio/_VG/Machines/air_alarm_warning.ogg");
    private static readonly SoundPathSpecifier DangerSound = new("/Audio/_VG/Machines/air_alarm_danger.ogg");

    /// <summary>vg13 data["modes"].</summary>
    private static readonly (string Name, string Desc)[] Modes =
    {
        ("Filtering", "Scrubs out contaminants"),
        ("Replace Air", "Siphons out air while replacing"),
        ("Panic", "Siphons air out of the room"),
        ("Cycle", "Siphons air before replacing"),
        ("Fill", "Shuts off scrubbers and opens vents"),
        ("Fire", "Removes checks on vents and scrubbers"),
        ("Off", "Shuts off vents and scrubbers"),
    };

    /// <summary>vg13 XGM noteworthy gases that SS14 has: names and short names.</summary>
    private static readonly (string Id, string Name, string Short)[] Gases =
    {
        ("oxygen", "Oxygen", "O2"),
        ("nitrogen", "Nitrogen", "N2"),
        ("carbon_dioxide", "Carbon Dioxide", "CO2"),
        ("plasma", "Plasma", "Plasma"),
        ("sleeping_agent", "Sleeping Agent", "N2O"),
    };

    /// <summary>vg13 area vars an air alarm uses: atmosalm, doors_overridden, doors_down.</summary>
    private sealed class AreaState
    {
        public int AtmosAlarm;
        public bool Overridden;
        public bool DoorsDown;
    }

    private readonly Dictionary<VgArea, AreaState> _areaStates = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAirAlarmComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAirAlarmComponent, ComponentShutdown>((_, c, _) => StopSound(c));
        SubscribeLocalEvent<VgAirAlarmComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgAirAlarmComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgAirAlarmComponent, VgNanoDataEvent>(OnData);
        SubscribeLocalEvent<VgAirAlarmComponent, VgNanoActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<VgAirAlarmComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        ent.Comp.Config = VgAirAlarmConfig.Of(Preset(ent.Comp.Preset));
        // vg13 first_run(): named after its area.
        if (_areas.GetArea(ent) is { Name.Length: > 0 } area)
            _meta.SetEntityName(ent, $"{area.Name} Air Alarm");
    }

    private VgAirAlarmPresetPrototype Preset(string id)
    {
        if (_proto.TryIndex<VgAirAlarmPresetPrototype>(id, out var preset))
            return preset;
        Log.Error($"Unknown air alarm preset {id}.");
        return _proto.Index<VgAirAlarmPresetPrototype>("VgAirAlarmHuman");
    }

    /// <summary>vg13 stat checks: powered, built and not shorted (its wires exposed don't stop it).</summary>
    private bool Working(EntityUid uid) => _power.IsPowered(uid);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAirAlarmComponent>();
        var due = new List<Entity<VgAirAlarmComponent>>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            due.Add((uid, comp));
        }
        foreach (var ent in due)
        {
            if (Deleted(ent))
                continue;
            Process(ent);
        }
    }

    #region Area

    /// <summary>The vents and scrubbers an alarm runs: those in its vg13 area (on a map without areas, those near it).</summary>
    private (List<EntityUid> Vents, List<EntityUid> Scrubbers) Devices(EntityUid alarm)
    {
        var vents = new List<EntityUid>();
        var scrubbers = new List<EntityUid>();
        var area = _areas.GetArea(alarm);
        var xform = Transform(alarm);
        var grid = xform.GridUid;
        var pos = xform.LocalPosition;

        bool Here(EntityUid uid, TransformComponent x)
        {
            if (!x.Anchored || x.GridUid != grid)
                return false;
            return area != null ? _areas.GetArea(uid) == area : (x.LocalPosition - pos).Length() <= NoAreaRange;
        }

        var ventQuery = EntityQueryEnumerator<VgVentPumpComponent, TransformComponent>();
        while (ventQuery.MoveNext(out var uid, out _, out var x))
        {
            if (Here(uid, x))
                vents.Add(uid);
        }
        var scrubQuery = EntityQueryEnumerator<VgScrubberComponent, TransformComponent>();
        while (scrubQuery.MoveNext(out var uid, out _, out var x))
        {
            if (Here(uid, x))
                scrubbers.Add(uid);
        }
        // vg13 numbers them as they report in; here by position, so the numbers stay put.
        int Order(EntityUid a, EntityUid b)
        {
            var pa = Transform(a).LocalPosition;
            var pb = Transform(b).LocalPosition;
            return pa.Y != pb.Y ? pb.Y.CompareTo(pa.Y) : pa.X.CompareTo(pb.X);
        }
        vents.Sort(Order);
        scrubbers.Sort(Order);
        return (vents, scrubbers);
    }

    /// <summary>The working alarms of an alarm's area, itself included.</summary>
    private List<Entity<VgAirAlarmComponent>> AreaAlarms(EntityUid alarm, bool working = true)
    {
        var area = _areas.GetArea(alarm);
        var result = new List<Entity<VgAirAlarmComponent>>();
        if (area == null)
        {
            result.Add((alarm, Comp<VgAirAlarmComponent>(alarm)));
            return result;
        }
        var grid = Transform(alarm).GridUid;
        var query = EntityQueryEnumerator<VgAirAlarmComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (xform.GridUid == grid && (!working || Working(uid) || uid == alarm) && _areas.GetArea(uid) == area)
                result.Add((uid, comp));
        }
        return result;
    }

    private AreaState? State(EntityUid alarm)
    {
        if (_areas.GetArea(alarm) is not { } area)
            return null;
        if (!_areaStates.TryGetValue(area, out var state))
            _areaStates[area] = state = new AreaState();
        return state;
    }

    /// <summary>vg13 area updateDangerLevel(): the worst its alarms report; true if it changed.</summary>
    private bool UpdateAreaDanger(EntityUid alarm)
    {
        var state = State(alarm);
        if (state == null)
            return true;
        var danger = 0;
        foreach (var other in AreaAlarms(alarm, working: false))
        {
            if (!Working(other))
                continue;
            danger = Math.Max(danger, other.Comp.AlarmActivated ? 2 : other.Comp.DangerLevel);
        }
        if (danger == state.AtmosAlarm)
            return false;
        var was = state.AtmosAlarm;
        state.AtmosAlarm = danger;
        // vg13: firelocks come down going to danger 2 and go up again leaving it, unless overridden.
        if (danger == 2 || was == 2)
            UpdateFirelocks(alarm, state);
        foreach (var other in AreaAlarms(alarm))
            UpdateIcon(other);
        return true;
    }

    /// <summary>vg13 area UpdateFirelocks(): the area's firelocks shut in an atmos alert unless overridden.</summary>
    private void UpdateFirelocks(EntityUid alarm, AreaState state)
    {
        var close = state.AtmosAlarm == 2 && !state.Overridden;
        if (close == state.DoorsDown)
            return;
        state.DoorsDown = close;
        var area = _areas.GetArea(alarm);
        var grid = Transform(alarm).GridUid;
        var query = EntityQueryEnumerator<FirelockComponent, DoorComponent, TransformComponent>();
        var doors = new List<(EntityUid, DoorComponent)>();
        while (query.MoveNext(out var uid, out _, out var door, out var xform))
        {
            if (xform.GridUid == grid && _areas.GetArea(uid) == area)
                doors.Add((uid, door));
        }
        foreach (var (uid, door) in doors)
        {
            if (close)
                _doors.TryClose(uid, door);
            else
                _doors.TryOpen(uid, door);
        }
    }

    #endregion

    #region Process

    /// <summary>vg13 process().</summary>
    private void Process(Entity<VgAirAlarmComponent> ent)
    {
        var (uid, comp) = ent;
        if (!Working(uid))
        {
            UpdateIcon(ent);
            UpdateSound(ent);
            return;
        }
        if (!comp.Started)
        {
            // vg13 first_run(): its preset's settings sent to the area's vents and scrubbers.
            comp.Started = true;
            ApplyMode(ent);
        }

        var env = _atmos.GetContainingMixture(uid, excite: true);
        if (env != null)
            Regulate(ent, env);

        var old = comp.DangerLevel;
        var danger = LocalDanger(comp, env);
        if (danger < old)
            comp.DangerAvertedConfidence++;
        // Up at once; down only once it's been better a few ticks running.
        if (old < danger || comp.DangerAvertedConfidence >= 5 && danger < old)
        {
            comp.DangerLevel = danger;
            comp.DangerAvertedConfidence = 0;
            UpdateAreaDanger(uid);
            UpdateIcon(ent);
        }

        var pressure = env?.Pressure ?? 0f;
        if (comp.Mode == ModeCycle && pressure < Atmospherics.OneAtmosphere * 0.05f)
        {
            comp.Mode = ModeFill;
            ApplyMode(ent);
        }
        if (comp.Mode == ModeFill && pressure >= TargetPressure(comp) * 0.95f)
        {
            comp.Mode = ModeScrubbing;
            ApplyMode(ent);
        }

        Suppression(ent, env);
        UpdateIcon(ent);
        UpdateSound(ent);
    }

    private static float TargetPressure(VgAirAlarmComponent comp) => (comp.Config.Pressure[1] + comp.Config.Pressure[2]) / 2;

    /// <summary>vg13's thermostat: moves up to 10 kJ a tick into or out of a quarter of its tile's air.</summary>
    private void Regulate(Entity<VgAirAlarmComponent> ent, GasMixture env)
    {
        var comp = ent.Comp;
        var target = comp.Config.TargetTemperature;
        if (env.Temperature >= target - 2 && env.Temperature <= target + 2 && comp.Regulating == null)
            return;
        // A target outside the safe range is held at its edge.
        var actual = target;
        if (VgAirAlarmConfig.Danger(comp.Config.Temperature, actual) != 0)
            actual = Math.Clamp(actual, comp.Config.Temperature[1], comp.Config.Temperature[2]);

        var changed = false;
        if (comp.Regulating == null)
        {
            comp.Regulating = env.Temperature > target ? "cooling" : "heating";
            changed = true;
        }
        else if (comp.Regulating == "heating" && env.Temperature > target)
        {
            comp.Regulating = "cooling";
            changed = true;
        }
        else if (comp.Regulating == "cooling" && env.Temperature < target)
        {
            comp.Regulating = "heating";
            changed = true;
        }
        if (changed)
            _popup.PopupEntity($"The {Name(ent)} clicks as it starts {comp.Regulating} the room.", ent);

        if (env.Volume <= 0 || env.TotalMoles <= 0)
            return;
        var gas = env.RemoveRatio(Math.Min(1f, RegulatedVolume / env.Volume));
        var capacity = _atmos.GetHeatCapacity(gas, true);
        if (capacity > 0)
        {
            var energy = MathF.Min(MathF.Abs(capacity * (gas.Temperature - actual)), MaxEnergyChange);
            if (env.Temperature > actual && gas.Temperature >= MinTemperature)
                gas.Temperature -= energy / capacity;
            else if (env.Temperature < actual && gas.Temperature <= MaxTemperature)
                gas.Temperature += energy / capacity;
        }
        _atmos.Merge(env, gas);

        if (MathF.Abs(env.Temperature - actual) <= 0.5f)
        {
            _popup.PopupEntity($"The {Name(ent)} clicks quietly as it stops {comp.Regulating} the room.", ent);
            comp.Regulating = null;
        }
    }

    /// <summary>vg13 calculate_local_danger_level().</summary>
    private static int LocalDanger(VgAirAlarmComponent comp, GasMixture? env)
    {
        // MAXIMUM ALARM (with gravelly voice).
        if (comp.AlarmWireCut)
            return 2;
        if (env == null)
            return 0;
        var config = comp.Config;
        var worst = Math.Max(VgAirAlarmConfig.Danger(config.Pressure, env.Pressure),
            VgAirAlarmConfig.Danger(config.Temperature, env.Temperature));
        var total = env.TotalMoles;
        if (total <= 0)
            return worst;
        var other = total;
        foreach (var (id, gas) in VgGasIds.Ids)
        {
            var moles = env.GetMoles(gas);
            other -= moles;
            if (config.Gases.TryGetValue(id, out var t))
                worst = Math.Max(worst, VgAirAlarmConfig.Danger(t, moles / total * env.Pressure));
        }
        return Math.Max(worst, VgAirAlarmConfig.Danger(config.Other, MathF.Max(other, 0) / total * env.Pressure));
    }

    /// <summary>vg13 auto_suppress: a quarter of the area on fire turns on fire suppression, and no fire turns it back.</summary>
    private void Suppression(Entity<VgAirAlarmComponent> ent, GasMixture? env)
    {
        var comp = ent.Comp;
        var fireSuppression = comp.Preset == "VgAirAlarmFireSuppression";
        if (!comp.AutoSuppress && !fireSuppression)
            return;
        if (_areas.GetArea(ent) is not { } area || !_areas.TryGetTile(ent, out var grid, out _) ||
            !TryComp<VgAreaMapComponent>(grid, out var areaMap))
            return;
        var tiles = _areas.TilesOf(areaMap, a => a == area);
        var fires = tiles.Count(t => _atmos.IsHotspotActive(grid, t));
        if (comp.AutoSuppress && tiles.Count > 0 && fires >= (int) MathF.Ceiling(tiles.Count * 0.25f))
        {
            comp.Mode = ModeFire;
            SetPreset(ent, "VgAirAlarmFireSuppression", cycle: false);
            foreach (var alarm in AreaAlarms(ent))
                alarm.Comp.AutoSuppress = false;
        }
        else if (fireSuppression && fires == 0 && env != null &&
                 MathF.Abs(env.Temperature - comp.Config.TargetTemperature) <= 2 &&
                 env.Pressure <= TargetPressure(comp) * 1.05f)
        {
            comp.Mode = ModeScrubbing;
            SetPreset(ent, "VgAirAlarmHuman", cycle: false);
            foreach (var alarm in AreaAlarms(ent))
                alarm.Comp.AutoSuppress = true;
        }
    }

    #endregion

    #region Devices

    private void Signal(EntityUid device, params (string Key, object Value)[] data)
    {
        var dict = new Dictionary<string, string> { ["sigtype"] = "command" };
        foreach (var (key, value) in data)
        {
            dict[key] = value switch
            {
                bool b => b ? "1" : "0",
                float f => f.ToString(CultureInfo.InvariantCulture),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
            };
        }
        var ev = new VgAtmosSignalEvent(dict);
        RaiseLocalEvent(device, ref ev);
    }

    /// <summary>vg13 apply_mode(): the mode's settings to every vent and scrubber of the area.</summary>
    private void ApplyMode(Entity<VgAirAlarmComponent> ent)
    {
        var comp = ent.Comp;
        var target = TargetPressure(comp);
        var (vents, scrubbers) = Devices(ent);
        var preset = Preset(comp.Preset);

        (string, object)[] Scrubbing(int checks)
        {
            var data = new List<(string, object)> { ("power", true), ("checks", checks), ("scrubbing", true), ("panic_siphon", false) };
            foreach (var (id, _) in VgGasIds.Ids)
                data.Add((id + "_scrub", preset.Scrubbed.Contains(id)));
            return data.ToArray();
        }

        switch (comp.Mode)
        {
            case ModeScrubbing:
                foreach (var s in scrubbers)
                    Signal(s, Scrubbing(1));
                foreach (var v in vents)
                    Signal(v, ("power", true), ("checks", 1), ("set_external_pressure", target));
                break;
            case ModePanic or ModeCycle:
                foreach (var s in scrubbers)
                    Signal(s, ("power", true), ("panic_siphon", true));
                foreach (var v in vents)
                    Signal(v, ("power", false));
                break;
            case ModeReplacement:
                foreach (var s in scrubbers)
                    Signal(s, ("power", true), ("panic_siphon", true));
                foreach (var v in vents)
                    Signal(v, ("power", true), ("checks", 1), ("set_external_pressure", target));
                break;
            case ModeFill:
                foreach (var s in scrubbers)
                    Signal(s, ("power", false));
                foreach (var v in vents)
                    Signal(v, ("power", true), ("checks", 0), ("set_external_pressure", target));
                break;
            case ModeOff:
                foreach (var s in scrubbers)
                    Signal(s, ("power", false));
                foreach (var v in vents)
                    Signal(v, ("power", false));
                break;
            case ModeFire:
                foreach (var s in scrubbers)
                    Signal(s, Scrubbing(0));
                foreach (var v in vents)
                    Signal(v, ("power", true), ("checks", 1));
                break;
        }
    }

    #endregion

    #region Settings

    /// <summary>vg13 apply_preset(): the preset to every alarm of the area; cycles the air unless told not to.</summary>
    public void SetPreset(Entity<VgAirAlarmComponent> ent, string preset, bool cycle)
    {
        foreach (var alarm in AreaAlarms(ent))
        {
            alarm.Comp.Preset = preset;
            alarm.Comp.Config = VgAirAlarmConfig.Of(Preset(preset));
        }
        if (cycle)
            ent.Comp.Mode = ModeCycle;
        ApplyMode(ent);
    }

    public void SetLocked(Entity<VgAirAlarmComponent> ent, bool locked)
    {
        ent.Comp.Locked = locked;
        _nano.Update(ent);
    }

    public void SetAlarmWireCut(Entity<VgAirAlarmComponent> ent, bool cut)
    {
        ent.Comp.AlarmWireCut = cut;
    }

    public void SetMode(Entity<VgAirAlarmComponent> ent, int mode)
    {
        ent.Comp.Mode = Math.Clamp(mode, ModeScrubbing, ModeOff);
        ApplyMode(ent);
    }

    private void SetTemperature(Entity<VgAirAlarmComponent> ent, float temperature)
    {
        foreach (var alarm in AreaAlarms(ent))
            alarm.Comp.Config.TargetTemperature = temperature;
    }

    /// <summary>vg13 set_threshold(): env is a gas id, "other", "pressure" or "temperature"; index 0 to 3.</summary>
    private void SetThreshold(Entity<VgAirAlarmComponent> ent, string env, int index, float value)
    {
        value = MathF.Max(value, -1);
        switch (env)
        {
            case "temperature":
                value = MathF.Min(value, 5000);
                break;
            case "pressure":
                value = MathF.Min(value, 50 * Atmospherics.OneAtmosphere);
                break;
            default:
                if (env != "other" && !VgGasIds.Ids.ContainsKey(env))
                    return;
                value = MathF.Round(MathF.Min(value, 200) * 100) / 100;
                break;
        }
        foreach (var alarm in AreaAlarms(ent))
        {
            var config = alarm.Comp.Config;
            var t = env switch
            {
                "temperature" => config.Temperature,
                "pressure" => config.Pressure,
                "other" => config.Other,
                _ => config.Gases.TryGetValue(env, out var g) ? g : config.Gases[env] = [-1, -1, -1, -1],
            };
            VgAirAlarmConfig.Adjust(t, index, value);
        }
        ApplyMode(ent);
    }

    private void SetAlarm(Entity<VgAirAlarmComponent> ent, bool on)
    {
        foreach (var alarm in AreaAlarms(ent))
            alarm.Comp.AlarmActivated = on;
        UpdateAreaDanger(ent);
        foreach (var alarm in AreaAlarms(ent))
            UpdateIcon(alarm);
    }

    #endregion

    #region Look

    private int IconLevel(Entity<VgAirAlarmComponent> ent)
    {
        var area = State(ent)?.AtmosAlarm ?? 0;
        return Math.Max(ent.Comp.DangerLevel, area - 1);
    }

    /// <summary>vg13 update_icon(): alarm0, alarm2 (the yellow, a caution) or alarm1 (the red, a danger).</summary>
    private void UpdateIcon(Entity<VgAirAlarmComponent> ent)
    {
        var level = IconLevel(ent);
        _appearance.SetData(ent, AtmosMonitorVisuals.AlarmType,
            level switch { 0 => AtmosAlarmType.Normal, 1 => AtmosAlarmType.Warning, _ => AtmosAlarmType.Danger });
    }

    /// <summary>vg13 update_sound(): the warning sound in a caution, the danger sound in a danger, looping.</summary>
    private void UpdateSound(Entity<VgAirAlarmComponent> ent)
    {
        var comp = ent.Comp;
        var level = Working(ent) ? IconLevel(ent) : 0;
        if (level == comp.SoundLevel && (level == 0 || comp.Sound != null))
            return;
        StopSound(comp);
        comp.SoundLevel = level;
        if (level == 0)
            return;
        comp.Sound = _audio.PlayPvs(level == 1 ? WarnSound : DangerSound, ent,
            AudioParams.Default.WithLoop(true).WithVolume(-6f))?.Entity;
    }

    private void StopSound(VgAirAlarmComponent comp)
    {
        comp.Sound = _audio.Stop(comp.Sound);
        comp.SoundLevel = 0;
    }

    #endregion

    #region Interaction

    private void OnActivate(Entity<VgAirAlarmComponent> ent, ref ActivateInWorldEvent args)
    {
        // vg13 attack_hand(): with the wires exposed it's the wires.
        if (args.Handled || !args.Complex || TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 attackby(): an ID or PDA with atmospherics access locks and unlocks it.</summary>
    private void OnInteractUsing(Entity<VgAirAlarmComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<IdCardComponent>(args.Used) && !HasComp<PdaComponent>(args.Used))
            return;
        if (TryComp<WiresPanelComponent>(ent, out var panel) && panel.Open)
            return;
        args.Handled = true;
        if (!Working(ent))
        {
            _popup.PopupEntity("It does nothing", ent, args.User);
            return;
        }
        if (!_access.IsAllowed(args.User, ent))
        {
            _popup.PopupEntity("Access denied.", ent, args.User);
            return;
        }
        ent.Comp.Locked = !ent.Comp.Locked;
        _popup.PopupEntity($"You {(ent.Comp.Locked ? "lock" : "unlock")} the Air Alarm interface.", ent, args.User);
        _nano.Update(ent);
    }

    /// <summary>vg13 buttonCheck(): unlocked, or a silicon.</summary>
    private bool CanUse(Entity<VgAirAlarmComponent> ent, EntityUid user)
    {
        return !ent.Comp.Locked || HasComp<SiliconLawBoundComponent>(user);
    }

    private void OnData(Entity<VgAirAlarmComponent> ent, ref VgNanoDataEvent args)
    {
        var comp = ent.Comp;
        var state = State(ent);
        var (vents, scrubbers) = Devices(ent);
        var areaName = _areas.GetArea(ent)?.Name ?? Name(ent);

        Dictionary<string, object?> Bounds(float[] t) => new()
        {
            ["min2"] = t[0], ["min1"] = t[1], ["max1"] = t[2], ["max2"] = t[3],
        };

        var ventData = new List<Dictionary<string, object?>>();
        for (var i = 0; i < vents.Count; i++)
        {
            var v = Comp<VgVentPumpComponent>(vents[i]);
            ventData.Add(new()
            {
                ["id"] = GetNetEntity(vents[i]).Id,
                ["name"] = $"{areaName} Vent Pump #{i + 1}",
                ["power"] = v.On,
                ["direction"] = v.Release ? 1 : 0,
                ["checks"] = v.Checks,
                ["external"] = v.ExternalBound,
                ["internal"] = v.InternalBound,
            });
        }
        var scrubberData = new List<Dictionary<string, object?>>();
        for (var i = 0; i < scrubbers.Count; i++)
        {
            var s = Comp<VgScrubberComponent>(scrubbers[i]);
            scrubberData.Add(new()
            {
                ["id"] = GetNetEntity(scrubbers[i]).Id,
                ["name"] = $"{areaName} Air Scrubber #{i + 1}",
                ["power"] = s.On,
                ["scrubbing"] = s.Scrubbing && !s.Panic ? 1 : 0,
                ["checks"] = s.Checks,
                ["external"] = s.ExternalBound,
                ["internal"] = s.InternalBound,
                ["gases"] = Gases.Select(g => new Dictionary<string, object?>
                {
                    ["id"] = g.Id, ["short"] = g.Short, ["on"] = s.Gases.Contains(VgGasIds.Ids[g.Id]),
                }).ToList(),
            });
        }

        var silicon = HasComp<SiliconLawBoundComponent>(args.Actor);
        args.Data = new Dictionary<string, object?>
        {
            ["air"] = AirStatus(comp),
            ["alarmActivated"] = comp.AlarmActivated,
            ["thresholds"] = new Dictionary<string, object?>
            {
                ["noteworthy_thresholds"] = Gases.Select(g => new Dictionary<string, object?>
                {
                    ["raw_values"] = Bounds(comp.Config.Gases.GetValueOrDefault(g.Id) ?? [-1, -1, -1, -1]),
                    ["name"] = g.Name,
                    ["id"] = g.Id,
                }).ToList(),
                ["other_threshold"] = comp.Config.Other.ToList(),
                ["pressure_threshold"] = comp.Config.Pressure.ToList(),
                ["temperature_threshold"] = comp.Config.Temperature.ToList(),
            },
            ["locked"] = comp.Locked && !silicon,
            ["siliconUser"] = silicon,
            ["rcon"] = comp.Rcon,
            ["target_temp"] = MathF.Round(comp.Config.TargetTemperature - Atmospherics.T0C, 2),
            ["atmos_alarm"] = state?.AtmosAlarm ?? 0,
            ["modes"] = Modes.Select(m => new Dictionary<string, object?> { ["name"] = m.Name, ["desc"] = m.Desc }).ToList(),
            ["mode"] = comp.Mode,
            ["presets"] = _proto.EnumeratePrototypes<VgAirAlarmPresetPrototype>().OrderBy(p => p.Order)
                .Select(p => new Dictionary<string, object?> { ["id"] = p.ID, ["name"] = p.Name, ["desc"] = p.Desc }).ToList(),
            ["preset"] = comp.Preset.Id,
            ["screen"] = comp.Screen,
            ["cycle_after_preset"] = comp.CycleAfterPreset,
            ["firedoor_override"] = state?.Overridden ?? false,
            ["suppression_mode"] = comp.AutoSuppress,
            ["vents"] = ventData,
            ["scrubbers"] = scrubberData,
        };
    }

    /// <summary>vg13 ui_air_status(): its tile's air and how each part of it stands against the thresholds.</summary>
    private Dictionary<string, object?>? AirStatus(VgAirAlarmComponent comp)
    {
        var owner = comp.Owner;
        var env = _atmos.GetContainingMixture(owner, excite: false);
        if (env == null || env.TotalMoles <= 0)
            return null;
        var total = env.TotalMoles;
        var gases = new List<Dictionary<string, object?>>();
        var worst = 0;
        var other = total;
        foreach (var (id, name, _) in Gases)
        {
            var moles = env.GetMoles(VgGasIds.Ids[id]);
            other -= moles;
            var danger = VgAirAlarmConfig.Danger(comp.Config.Gases.GetValueOrDefault(id) ?? [-1, -1, -1, -1], moles / total * env.Pressure);
            worst = Math.Max(worst, danger);
            gases.Add(new() { ["danger"] = danger, ["percentage"] = MathF.Round(moles / total * 100, 2), ["name"] = name });
        }
        other = MathF.Max(other, 0);
        var otherDanger = VgAirAlarmConfig.Danger(comp.Config.Other, other / total * env.Pressure);
        gases.Add(new() { ["danger"] = otherDanger, ["percentage"] = MathF.Round(other / total * 100, 2), ["name"] = "Other" });
        return new()
        {
            ["pressure"] = env.Pressure,
            ["temperature"] = env.Temperature,
            ["temperature_c"] = MathF.Round(env.Temperature - Atmospherics.T0C, 1),
            ["pressure_danger"] = VgAirAlarmConfig.Danger(comp.Config.Pressure, env.Pressure),
            ["temperature_danger"] = VgAirAlarmConfig.Danger(comp.Config.Temperature, env.Temperature),
            ["overall_danger"] = Math.Max(worst, otherDanger),
            ["noteworthy_gases"] = gases,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnAction(Entity<VgAirAlarmComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        // These two need no access.
        switch (args.Action)
        {
            case "screen" when args.TryGetInt("screen", out var screen):
                comp.Screen = Math.Clamp(screen, 1, 5);
                return;
            case "temperature" when args.TryGetFloat("value", out var celsius):
            {
                var unlocked = CanUse(ent, args.Actor);
                var max = unlocked ? MaxTargetTemperature : comp.Config.Temperature[2];
                var min = unlocked ? MinTargetTemperature : comp.Config.Temperature[1];
                var kelvin = MathF.Round(Math.Clamp(celsius + Atmospherics.T0C, min, max) * 100) / 100;
                SetTemperature(ent, kelvin);
                return;
            }
        }

        if (!CanUse(ent, args.Actor))
        {
            _popup.PopupEntity("It's locked!", ent, args.Actor);
            return;
        }

        switch (args.Action)
        {
            case "rcon" when args.TryGetInt("rcon", out var rcon):
                foreach (var alarm in AreaAlarms(ent))
                    alarm.Comp.Rcon = Math.Clamp(rcon, 1, 2);
                break;
            case "command":
                Command(ent, ref args);
                break;
            case "reset_thresholds":
                SetPreset(ent, comp.Preset, cycle: false);
                break;
            case "atmos_alarm":
                SetAlarm(ent, true);
                break;
            case "atmos_reset":
                SetAlarm(ent, false);
                break;
            case "enable_override" or "disable_override":
                if (State(ent) is { } state)
                {
                    state.Overridden = args.Action == "enable_override";
                    UpdateFirelocks(ent, state);
                }
                break;
            case "mode" when args.TryGetInt("mode", out var mode):
                SetMode(ent, mode);
                break;
            case "toggle_cycle_after_preset":
                comp.CycleAfterPreset = !comp.CycleAfterPreset;
                break;
            case "preset" when args.TryGetString("preset", out var preset) &&
                               _proto.HasIndex<VgAirAlarmPresetPrototype>(preset):
                SetPreset(ent, preset, comp.CycleAfterPreset);
                break;
            case "auto_suppress":
                comp.AutoSuppress = !comp.AutoSuppress;
                break;
        }
    }

    /// <summary>vg13 Topic() href_list["command"]: a setting of one vent or scrubber, or a threshold.</summary>
    private void Command(Entity<VgAirAlarmComponent> ent, ref VgNanoActionEvent args)
    {
        if (!args.TryGetString("command", out var command))
            return;
        if (command == "set_threshold")
        {
            if (args.TryGetString("env", out var env) && args.TryGetInt("var", out var index) && index is >= 1 and <= 4 &&
                args.TryGetFloat("value", out var threshold))
                SetThreshold(ent, env, index - 1, threshold);
            return;
        }

        // The device: one of this alarm's own.
        if (!args.TryGetInt("id", out var id) || !TryGetEntity(new NetEntity(id), out var device))
            return;
        var (vents, scrubbers) = Devices(ent);
        if (!vents.Contains(device.Value) && !scrubbers.Contains(device.Value))
            return;
        var hasValue = args.TryGetFloat("val", out var val) || args.TryGetFloat("value", out val);
        if (!hasValue)
            return;

        if (VgGasIds.Ids.ContainsKey(command))
        {
            Signal(device.Value, (command + "_scrub", val != 0));
            return;
        }
        switch (command)
        {
            case "set_external_pressure":
                Signal(device.Value, (command, Math.Clamp(val, 0, 1000 + Atmospherics.OneAtmosphere)));
                break;
            case "set_internal_pressure":
                Signal(device.Value, (command, Math.Clamp(val, 0, 50 * Atmospherics.OneAtmosphere)));
                break;
            case "power" or "checks" or "panic_siphon" or "scrubbing" or "direction":
                Signal(device.Value, (command, (int) val));
                break;
        }
    }

    #endregion
}
