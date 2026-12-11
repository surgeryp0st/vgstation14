using System.Linq;
using System.Globalization;
using Content.Server._VG.NanoUI;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Atmos.Pipes;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Security;
using Content.Server.Atmos.Portable;
using Content.Shared._VG.Atmos;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.SubFloor;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos.Pipes;

/// <summary>
///     vg13's atmos devices (ATMOSPHERICS/components) on vg13's pipe networks: what each does every 2 s
///     (process()), its icon (update_icon()), its radio commands (receive_signal()) and its control window.
/// </summary>
public sealed partial class VgAtmosDeviceSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedSubFloorHideSystem _subFloor = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPipeNetSystem _nets = default!;

    /// <summary>vg13 vent bounds are clamped to 50 atmospheres.</summary>
    private const float MaxBound = Atmospherics.OneAtmosphere * 50;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgVentPumpComponent, VgPipeProcessEvent>(OnVentProcess);
        SubscribeLocalEvent<VgVentPumpComponent, VgAtmosSignalEvent>(OnVentSignal);
        SubscribeLocalEvent<VgDualPortVentComponent, VgPipeProcessEvent>(OnDualVentProcess);
        SubscribeLocalEvent<VgDualPortVentComponent, VgAtmosSignalEvent>(OnDualVentSignal);
        SubscribeLocalEvent<VgScrubberComponent, VgPipeProcessEvent>(OnScrubberProcess);
        SubscribeLocalEvent<VgScrubberComponent, VgAtmosSignalEvent>(OnScrubberSignal);
        SubscribeLocalEvent<VgInjectorComponent, VgPipeProcessEvent>(OnInjectorProcess);
        SubscribeLocalEvent<VgInjectorComponent, VgAtmosSignalEvent>(OnInjectorSignal);
        SubscribeLocalEvent<VgPassiveVentComponent, VgPipeProcessEvent>(OnPassiveVentProcess);
        SubscribeLocalEvent<VgConnectorComponent, VgPipeProcessEvent>(OnConnectorProcess);

        SubscribeLocalEvent<VgGasPumpComponent, VgPipeProcessEvent>(OnPumpProcess);
        SubscribeLocalEvent<VgGasPumpComponent, VgAtmosSignalEvent>(OnPumpSignal);
        SubscribeLocalEvent<VgVolumePumpComponent, VgPipeProcessEvent>(OnVolumePumpProcess);
        SubscribeLocalEvent<VgVolumePumpComponent, VgAtmosSignalEvent>(OnVolumePumpSignal);
        SubscribeLocalEvent<VgPassiveGateComponent, VgPipeProcessEvent>(OnGateProcess);
        SubscribeLocalEvent<VgPassiveGateComponent, VgAtmosSignalEvent>(OnGateSignal);
        SubscribeLocalEvent<VgValveComponent, MapInitEvent>(OnValveInit);
        SubscribeLocalEvent<VgValveComponent, ActivateInWorldEvent>(OnValveActivate);
        SubscribeLocalEvent<VgValveComponent, VgAtmosSignalEvent>(OnValveSignal);
        SubscribeLocalEvent<VgTValveComponent, MapInitEvent>(OnTValveInit);
        SubscribeLocalEvent<VgTValveComponent, ActivateInWorldEvent>(OnTValveActivate);
        SubscribeLocalEvent<VgTValveComponent, VgAtmosSignalEvent>(OnTValveSignal);

        SubscribeLocalEvent<VgGasFilterComponent, VgPipeProcessEvent>(OnFilterProcess);
        SubscribeLocalEvent<VgGasMixerComponent, VgPipeProcessEvent>(OnMixerProcess);

        SubscribeLocalEvent<GasCanisterComponent, VgPortableAirEvent>((_, c, ref ev) => ev.Air = c.Air);
        SubscribeLocalEvent<PortableScrubberComponent, VgPortableAirEvent>((_, c, ref ev) => ev.Air = c.Air);
        SubscribeLocalEvent<VgPortablePumpComponent, VgPortableAirEvent>((_, c, ref ev) => ev.Air = c.Air);

        InitializeUi();
        InitializeHeat();
        InitializeConditionalValve();
        InitializeThermal();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateValves();
    }

    #region Helpers

    /// <summary>Sends vg13's radio command to every device with this id tag on <paramref name="sender"/>'s grid.</summary>
    public void Send(EntityUid sender, Dictionary<string, string> data)
    {
        if (!data.TryGetValue("tag", out var tag) || tag.Length == 0)
            return;
        data.TryAdd("sigtype", "command");
        var grid = Transform(sender).GridUid;
        var targets = new List<EntityUid>();
        var query = EntityQueryEnumerator<VgIdTagComponent, VgAtmosComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var idTag, out _, out var xform))
        {
            if (idTag.IdTag == tag && xform.GridUid == grid)
                targets.Add(uid);
        }
        foreach (var uid in targets)
        {
            var ev = new VgAtmosSignalEvent(new Dictionary<string, string>(data));
            RaiseLocalEvent(uid, ref ev);
        }
    }

    private static bool Has(Dictionary<string, string> data, string key, out float value)
    {
        value = 0;
        return data.TryGetValue(key, out var text) &&
               float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>vg13 signal checks: tag (the sender matched it), sigtype command, and the type if given.</summary>
    private static bool Command(Dictionary<string, string> data, string? type)
    {
        if (data.GetValueOrDefault("sigtype") != "command")
            return false;
        return type == null || !data.TryGetValue("type", out var t) || t == type;
    }

    private VgAtmosComponent Atmos(EntityUid uid) => Comp<VgAtmosComponent>(uid);

    private bool Powered(EntityUid uid) => _power.IsPowered(uid);

    private bool Node(EntityUid uid, int port) => _nets.Node(uid, Atmos(uid), port) != null;

    /// <summary>vg13 air_contents.volume + network.volume: the output volume a pump fills.</summary>
    private float OutputVolume(EntityUid uid, int port)
    {
        return Atmos(uid).Air[port].Volume + (_nets.Net(uid, port)?.Volume ?? 0);
    }

    private GasMixture? Room(EntityUid uid) => _atmos.GetContainingMixture(uid, excite: true);

    /// <summary>vg13 exposed(): above the floor, or no floor tile over it.</summary>
    private bool Exposed(EntityUid uid)
    {
        var xform = Transform(uid);
        if (!Atmos(uid).Hidden || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return true;
        return !_subFloor.HasFloorCover(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates));
    }

    /// <summary>vg13 update_icon(): the icon state and overlays a device shows.</summary>
    private void SetIcon(EntityUid uid, string state, params string[] overlays)
    {
        var comp = Atmos(uid);
        if (comp.IconState == state && comp.Overlays.SequenceEqual(overlays))
            return;
        comp.IconState = state;
        comp.Overlays = overlays.ToList();
        Dirty(uid, comp);
    }

    private void SetUnderlays(EntityUid uid, params string[] underlays)
    {
        var comp = Atmos(uid);
        if (comp.Underlays.SequenceEqual(underlays))
            return;
        comp.Underlays = underlays.ToList();
        Dirty(uid, comp);
    }

    /// <summary>Moves <paramref name="moles"/> of <paramref name="from"/> into <paramref name="to"/>.</summary>
    private void Move(GasMixture from, GasMixture to, float moles)
    {
        if (moles <= 0)
            return;
        _atmos.Merge(to, from.Remove(moles));
    }

    #endregion

    #region Vents

    private void OnVentProcess(Entity<VgVentPumpComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        UpdateVentIcon(ent);
        if (_timing.CurTime < c.Hibernate || !Node(ent, 0) || !Powered(ent) || !c.On || c.Welded)
            return;
        if (Room(ent) is not { } room)
            return;
        var air = Atmos(ent).Air[0];

        var delta = 10000f;
        if (c.Release)
        {
            if ((c.Checks & 1) != 0)
                delta = MathF.Min(delta, c.ExternalBound - room.Pressure);
            if ((c.Checks & 2) != 0)
                delta = MathF.Min(delta, air.Pressure - c.InternalBound);
        }
        else
        {
            if ((c.Checks & 1) != 0)
                delta = MathF.Min(delta, room.Pressure - c.ExternalBound);
            if ((c.Checks & 2) != 0)
                delta = MathF.Min(delta, c.InternalBound - air.Pressure);
        }

        if ((room.Temperature > 0 || air.Temperature > 0) && delta > 0.5f)
        {
            if (c.Release)
            {
                var temperature = air.Temperature > 0 ? air.Temperature : room.Temperature;
                Move(air, room, delta * room.Volume / (temperature * Atmospherics.R));
            }
            else
            {
                var temperature = room.Temperature > 0 ? room.Temperature : air.Temperature;
                var moles = delta * OutputVolume(ent, 0) / (temperature * Atmospherics.R);
                // vg13: limit flow rate from turfs.
                moles = MathF.Min(moles, room.TotalMoles * air.Volume / room.Volume);
                Move(room, air, moles);
            }
            _nets.Touch(ent, 0);
        }
        else if (c.Release && c.Checks == 1)
        {
            // vg13 (Bay): 99% of vents rest 5 to 10 s with nothing to do.
            c.Hibernate = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(5f, 10f));
        }
    }

    private void UpdateVentIcon(Entity<VgVentPumpComponent> ent)
    {
        var c = ent.Comp;
        var overlay = c.On && Powered(ent) ? c.Release ? "out" : "in" : null;
        if (overlay != null)
            SetIcon(ent, c.Welded ? "weld" : "base", overlay);
        else
            SetIcon(ent, c.Welded ? "weld" : "base");
        SetUnderlays(ent, "bezel");
    }

    private void OnVentSignal(Entity<VgVentPumpComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, "vent"))
            return;
        var c = ent.Comp;
        if (Has(d, "power", out var power))
            c.On = power != 0;
        if (d.ContainsKey("power_toggle"))
            c.On = !c.On;
        if (Has(d, "checks", out var checks))
            c.Checks = (int) checks;
        if (d.ContainsKey("checks_toggle"))
            c.Checks = c.Checks == 1 ? 0 : 1;
        if (Has(d, "direction", out var direction))
            c.Release = direction != 0;
        if (Has(d, "set_internal_pressure", out var internalPressure))
            c.InternalBound = Math.Clamp(internalPressure, 0, MaxBound);
        if (Has(d, "set_external_pressure", out var externalPressure))
            c.ExternalBound = Math.Clamp(externalPressure, 0, MaxBound);
        if (Has(d, "adjust_internal_pressure", out var adjustInternal))
            c.InternalBound = Math.Clamp(c.InternalBound + adjustInternal, 0, MaxBound);
        if (Has(d, "adjust_external_pressure", out var adjustExternal))
            c.ExternalBound = Math.Clamp(c.ExternalBound + adjustExternal, 0, MaxBound);
        c.Hibernate = TimeSpan.Zero;
        UpdateVentIcon(ent);
    }

    private void OnDualVentProcess(Entity<VgDualPortVentComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var prefix = Exposed(ent) ? "" : "h";
        SetIcon(ent, prefix + (c.On ? c.Release ? "out" : "in" : "off"));
        if (!c.On || Room(ent) is not { } room)
            return;
        var atmos = Atmos(ent);
        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];

        var delta = 10000f;
        if (c.Release)
        {
            if ((c.Checks & 1) != 0)
                delta = MathF.Min(delta, c.ExternalBound - room.Pressure);
            if ((c.Checks & 2) != 0)
                delta = MathF.Min(delta, air1.Pressure - c.InputMin);
        }
        else
        {
            if ((c.Checks & 1) != 0)
                delta = MathF.Min(delta, room.Pressure - c.ExternalBound);
            if ((c.Checks & 2) != 0)
                delta = MathF.Min(delta, c.OutputMax - air2.Pressure);
        }
        if (delta <= 0.5f)
            return;

        if (c.Release)
        {
            if (!Node(ent, 0) || room.Temperature <= 0 && air1.Temperature <= 0)
                return;
            var temperature = air1.Temperature > 0 ? air1.Temperature : room.Temperature;
            Move(air1, room, delta * room.Volume / (temperature * Atmospherics.R));
            _nets.Touch(ent, 0);
        }
        else
        {
            if (!Node(ent, 1) || room.Temperature <= 0 && air2.Temperature <= 0)
                return;
            var temperature = room.Temperature > 0 ? room.Temperature : air2.Temperature;
            var moles = delta * OutputVolume(ent, 1) / (temperature * Atmospherics.R);
            moles = MathF.Min(moles, room.TotalMoles * air2.Volume / room.Volume);
            Move(room, air2, moles);
            _nets.Touch(ent, 1);
        }
    }

    private void OnDualVentSignal(Entity<VgDualPortVentComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, null))
            return;
        var c = ent.Comp;
        if (Has(d, "power", out var power))
            c.On = power != 0;
        if (d.ContainsKey("power_toggle"))
            c.On = !c.On;
        if (Has(d, "direction", out var direction))
            c.Release = direction != 0;
        if (Has(d, "checks", out var checks))
            c.Checks = (int) checks;
        if (Has(d, "set_input_pressure", out var input))
            c.InputMin = Math.Clamp(input, 0, MaxBound);
        if (Has(d, "set_output_pressure", out var output))
            c.OutputMax = Math.Clamp(output, 0, MaxBound);
        if (Has(d, "set_external_pressure", out var external))
            c.ExternalBound = Math.Clamp(external, 0, MaxBound);
    }

    private void OnPassiveVentProcess(Entity<VgPassiveVentComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        SetIcon(ent, c.Welded ? "weld" : "base");
        SetUnderlays(ent, "bezel");
        if (!Node(ent, 0) || c.Welded || Room(ent) is not { } room)
            return;
        var air = Atmos(ent).Air[0];
        var delta = MathF.Min(10000f, MathF.Abs(room.Pressure - air.Pressure));
        if (room.Temperature <= 0 && air.Temperature <= 0 || delta <= 0.5f)
            return;
        if (room.Pressure < air.Pressure)
        {
            var temperature = room.Temperature > 0 ? room.Temperature : air.Temperature;
            Move(air, room, delta * room.Volume / (temperature * Atmospherics.R));
        }
        else
        {
            var temperature = air.Temperature > 0 ? air.Temperature : room.Temperature;
            var moles = delta * OutputVolume(ent, 0) / (temperature * Atmospherics.R);
            moles = MathF.Min(moles, room.TotalMoles * air.Volume / room.Volume);
            Move(room, air, moles);
        }
        _nets.Touch(ent, 0);
    }

    #endregion

    #region Scrubbers

    private void OnScrubberProcess(Entity<VgScrubberComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        if (Node(ent, 0) && Powered(ent) && !c.Welded && c.On && Room(ent) is { } room)
            Scrub(ent, room);
        UpdateScrubberIcon(ent);
    }

    private void Scrub(Entity<VgScrubberComponent> ent, GasMixture room)
    {
        var c = ent.Comp;
        var air = Atmos(ent).Air[0];

        // vg13 handle_stalling(): nothing goes into a pipe at 50 atmospheres.
        c.Stalled = air.Pressure >= MaxBound;
        if (c.Stalled)
            return;

        if (!c.Scrubbing)
        {
            c.Reducing = false;
            var siphoned = room.Remove(MathF.Min(1, c.VolumeRate / room.Volume) * room.TotalMoles);
            _atmos.Merge(air, siphoned);
            _nets.Touch(ent, 0);
            return;
        }

        if ((c.Checks & 2) != 0 && c.InternalBound - air.Pressure <= 0.05f)
        {
            c.Reducing = false;
            return;
        }

        var present = false;
        foreach (var gas in c.Gases)
        {
            if (room.GetMoles(gas) > 0)
            {
                present = true;
                break;
            }
        }
        var externalDelta = room.Pressure - c.ExternalBound;
        var reduce = (c.Checks & 1) != 0 && externalDelta > 0.05f;
        if (!present && !reduce)
        {
            c.Reducing = false;
            return;
        }

        var removed = room.Remove(MathF.Min(1, c.VolumeRate / room.Volume) * room.TotalMoles);
        var temperature = removed.Temperature > 0 ? removed.Temperature : air.Temperature;
        var filtered = new GasMixture { Temperature = temperature };
        foreach (var gas in c.Gases)
        {
            filtered.AdjustMoles(gas, removed.GetMoles(gas));
            removed.SetMoles(gas, 0);
        }

        // vg13: over the external bound it takes the extra too, to bring the room down.
        c.Reducing = reduce;
        if (reduce)
        {
            var extra = externalDelta * OutputVolume(ent, 0) / (temperature * Atmospherics.R);
            _atmos.Merge(filtered, removed.Remove(extra));
        }

        _atmos.Merge(air, filtered);
        _atmos.Merge(room, removed);
        _nets.Touch(ent, 0);
    }

    private void UpdateScrubberIcon(Entity<VgScrubberComponent> ent)
    {
        var c = ent.Comp;
        var prefix = Exposed(ent) ? "" : "h";
        if (c.Welded)
        {
            SetIcon(ent, prefix + "weld");
            return;
        }
        if (!Node(ent, 0) || !c.On || !Powered(ent))
        {
            SetIcon(ent, prefix + "off");
            return;
        }
        var state = c.Scrubbing ? "on" : "in";
        if (c.Stalled)
            state += "_stalled";
        else if (c.Scrubbing && (c.Gases.Contains(Gas.Oxygen) || c.Reducing))
            state += "1";
        SetIcon(ent, prefix + "off", state);
    }

    private void OnScrubberSignal(Entity<VgScrubberComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, "scrubber"))
            return;
        var c = ent.Comp;
        if (Has(d, "power", out var power))
            c.On = power != 0;
        if (d.ContainsKey("power_toggle"))
            c.On = !c.On;
        // vg13: panic siphons everything at 2000 L; must come before "scrubbing".
        if (Has(d, "panic_siphon", out var panic))
            SetPanic(c, panic != 0);
        if (d.ContainsKey("toggle_panic_siphon"))
            SetPanic(c, !c.Panic);
        if (Has(d, "scrubbing", out var scrubbing))
            c.Scrubbing = scrubbing != 0;
        if (d.ContainsKey("toggle_scrubbing"))
            c.Scrubbing = !c.Scrubbing;
        foreach (var (id, gas) in VgGasIds.Ids)
        {
            // vg13 "<gas>_scrub" = 1/0 and "toggle_<gas>_scrub".
            if (Has(d, id + "_scrub", out var scrub))
                SetGas(c, gas, scrub != 0);
            if (d.ContainsKey("toggle_" + id + "_scrub"))
                SetGas(c, gas, !c.Gases.Contains(gas));
        }
        if (Has(d, "checks", out var checks))
            c.Checks = (int) checks;
        if (d.ContainsKey("checks_toggle"))
            c.Checks = c.Checks != 0 ? 0 : 3;
        if (Has(d, "set_internal_pressure", out var internalPressure))
            c.InternalBound = Math.Clamp(internalPressure, 0, MaxBound);
        if (Has(d, "set_external_pressure", out var externalPressure))
            c.ExternalBound = Math.Clamp(externalPressure, 0, MaxBound);
        if (Has(d, "adjust_internal_pressure", out var adjustInternal))
            c.InternalBound = Math.Clamp(c.InternalBound + adjustInternal, 0, MaxBound);
        if (Has(d, "adjust_external_pressure", out var adjustExternal))
            c.ExternalBound = Math.Clamp(c.ExternalBound + adjustExternal, 0, MaxBound);
        UpdateScrubberIcon(ent);
    }

    private static void SetPanic(VgScrubberComponent c, bool panic)
    {
        c.Panic = panic;
        if (panic)
            c.On = true;
        c.Scrubbing = !panic;
        c.VolumeRate = panic ? 2000f : 1000f;
    }

    private static void SetGas(VgScrubberComponent c, Gas gas, bool scrub)
    {
        if (scrub)
            c.Gases.Add(gas);
        else
            c.Gases.Remove(gas);
    }

    #endregion

    #region Injectors and connectors

    private void OnInjectorProcess(Entity<VgInjectorComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        if (!Node(ent, 0))
        {
            c.On = false;
            SetIcon(ent, "exposed");
            return;
        }
        SetIcon(ent, c.On && Powered(ent) ? "hon" : "hoff");
        if (!c.On || !Powered(ent))
            return;
        Inject(ent);
    }

    private void Inject(Entity<VgInjectorComponent> ent)
    {
        var air = Atmos(ent).Air[0];
        if (air.Temperature <= 0 || Room(ent) is not { } room)
            return;
        Move(air, room, Atmospherics.OneAtmosphere * ent.Comp.VolumeRate / (air.Temperature * Atmospherics.R));
        _nets.Touch(ent, 0);
    }

    private void OnInjectorSignal(Entity<VgInjectorComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, "injector"))
            return;
        var c = ent.Comp;
        if (Has(d, "power", out var power))
            c.On = power != 0;
        if (d.ContainsKey("power_toggle"))
            c.On = !c.On;
        if (d.ContainsKey("inject"))
        {
            // vg13 inject(): one burst while off.
            if (!c.On)
                Inject(ent);
            return;
        }
        if (Has(d, "set_volume_rate", out var rate))
            c.VolumeRate = Math.Clamp(rate, 0, VgInjectorComponent.MaxRate);
    }

    /// <summary>vg13 portables_connector: the portable bolted on it shares the network.</summary>
    private void OnConnectorProcess(Entity<VgConnectorComponent> ent, ref VgPipeProcessEvent args)
    {
        var atmos = Atmos(ent);
        var portable = FindPortable(ent);
        var air = portable is { } p ? PortableAir(p) : null;
        SetIcon(ent, Exposed(ent) ? "intact" : "hintact");
        if (ent.Comp.Connected == portable && atmos.Extra == air)
        {
            if (air != null)
                _nets.Touch(ent, 0);
            return;
        }
        ent.Comp.Connected = portable;
        atmos.Extra = air;
        _nets.MarkDirty(ent);
    }

    private EntityUid? FindPortable(EntityUid connector)
    {
        var xform = Transform(connector);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        foreach (var uid in _maps.GetAnchoredEntities(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates)))
        {
            if (uid != connector && PortableAir(uid) != null)
                return uid;
        }
        return null;
    }

    /// <summary>A portable's air, if it can go on a connector (canisters, portable pumps and scrubbers).</summary>
    public GasMixture? PortableAir(EntityUid uid)
    {
        var ev = new VgPortableAirEvent();
        RaiseLocalEvent(uid, ref ev);
        return ev.Air;
    }

    /// <summary>The connector a portable is bolted onto, if any.</summary>
    public EntityUid? ConnectorOf(EntityUid portable)
    {
        var xform = Transform(portable);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        foreach (var uid in _maps.GetAnchoredEntities(grid, gridComp, _maps.TileIndicesFor(grid, gridComp, xform.Coordinates)))
        {
            if (HasComp<VgConnectorComponent>(uid) && Transform(uid).Anchored)
                return uid;
        }
        return null;
    }

    #endregion

    #region Pumps and gates

    private void OnPumpProcess(Entity<VgGasPumpComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var powered = Powered(ent);
        SetIcon(ent, !powered ? "intact_off" : $"intact_{(c.On ? "on" : "off")}");
        if (!powered || !c.On)
            return;
        var atmos = Atmos(ent);
        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        var delta = c.Target - air2.Pressure;
        if (delta <= 0.01f || air1.Temperature <= 0 && air2.Temperature <= 0)
            return;
        var temperature = air1.Temperature > 0 ? air1.Temperature : air2.Temperature;
        Move(air1, air2, delta * OutputVolume(ent, 1) / (temperature * Atmospherics.R));
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
    }

    private void OnPumpSignal(Entity<VgGasPumpComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, "gas pump") || !d.ContainsKey("type"))
            return;
        switch (d.GetValueOrDefault("command"))
        {
            case "power" when Has(d, "value", out var on):
                ent.Comp.On = on != 0;
                break;
            case "set_target_pressure" when Has(d, "value", out var pressure):
                ent.Comp.Target = Math.Clamp(pressure, 0, VgGasPumpComponent.MaxPressure);
                break;
        }
    }

    private void OnVolumePumpProcess(Entity<VgVolumePumpComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var powered = Powered(ent);
        UpdateVolumePumpIcon(ent, powered);
        if (!powered || !c.On || c.Rate < 1)
            return;
        var atmos = Atmos(ent);
        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        // vg13: it won't pump from nothing or against more than 9000 kPa.
        c.Stalled = air1.Pressure < 0.01f || air2.Pressure > 9000 + air1.Pressure;
        UpdateVolumePumpIcon(ent, powered);
        if (c.Stalled)
            return;
        // vg13 max(1, rate / volume): as written, it moves all of port 1 every time.
        var ratio = MathF.Max(1, c.Rate / air1.Volume);
        _atmos.Merge(air2, air1.RemoveRatio(MathF.Min(ratio, 1)));
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
    }

    private void UpdateVolumePumpIcon(Entity<VgVolumePumpComponent> ent, bool powered)
    {
        var c = ent.Comp;
        SetIcon(ent, !powered ? "intact_off" : c.On && c.Stalled ? "intact_stalled" : $"intact_{(c.On ? "on" : "off")}");
    }

    private void OnVolumePumpSignal(Entity<VgVolumePumpComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        if (!Command(d, "volume pump") || !d.ContainsKey("type"))
            return;
        switch (d.GetValueOrDefault("command"))
        {
            case "power" when Has(d, "value", out var on):
                ent.Comp.On = on != 0;
                break;
            case "set_transfer_rate" when Has(d, "value", out var rate):
                ent.Comp.Rate = Math.Clamp(rate, 0, VgVolumePumpComponent.MaxRate);
                break;
        }
    }

    private void OnGateProcess(Entity<VgPassiveGateComponent> ent, ref VgPipeProcessEvent args)
    {
        SetIcon(ent, $"intact_{(ent.Comp.Open ? "on" : "off")}");
        if (!ent.Comp.Open)
            return;
        var atmos = Atmos(ent);
        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        var delta = MathF.Min(10000, air1.Pressure - air2.Pressure);
        if (delta <= 0.5f || air1.Temperature <= 0 && air2.Temperature <= 0)
            return;
        var temperature = air1.Temperature > 0 ? air1.Temperature : air2.Temperature;
        Move(air1, air2, delta * OutputVolume(ent, 1) / (temperature * Atmospherics.R));
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
    }

    private void OnGateSignal(Entity<VgPassiveGateComponent> ent, ref VgAtmosSignalEvent args)
    {
        var d = args.Data;
        switch (d.GetValueOrDefault("command"))
        {
            case "gate_open":
                ent.Comp.Open = true;
                break;
            case "gate_close":
                ent.Comp.Open = false;
                break;
            case "gate_set" when Has(d, "state", out var state):
                ent.Comp.Open = state != 0;
                break;
            case "gate_toggle":
                ent.Comp.Open = !ent.Comp.Open;
                break;
        }
        SetIcon(ent, $"intact_{(ent.Comp.Open ? "on" : "off")}");
    }

    #endregion

    #region Valves

    /// <summary>vg13: a valve flicks for a second, then turns.</summary>
    private static readonly TimeSpan ValveTime = TimeSpan.FromSeconds(1);

    private void OnValveInit(Entity<VgValveComponent> ent, ref MapInitEvent args)
    {
        ApplyValve(ent);
    }

    private void ApplyValve(Entity<VgValveComponent> ent)
    {
        var atmos = Atmos(ent);
        atmos.Groups = ent.Comp.Open ? [0, 0] : null;
        SetIcon(ent, $"{ValvePrefix(ent)}{(ent.Comp.Open ? 1 : 0)}");
        _nets.MarkDirty(ent);
    }

    private string ValvePrefix(Entity<VgValveComponent> ent)
    {
        return Exposed(ent) ? "valve" : "hvalve";
    }

    private void OnValveActivate(Entity<VgValveComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        ToggleValve(ent);
    }

    /// <summary>vg13 valve open()/close(): the turning flick, and a second later the valve.</summary>
    public void ToggleValve(Entity<VgValveComponent> ent, bool? open = null)
    {
        var target = open ?? !ent.Comp.Open;
        if (ent.Comp.TurnAt != null || target == ent.Comp.Open)
            return;
        if (ent.Comp.Digital && !Powered(ent))
            return;
        SetIcon(ent, $"{ValvePrefix(ent)}{(ent.Comp.Open ? 1 : 0)}{(ent.Comp.Open ? 0 : 1)}");
        ent.Comp.TurnAt = _timing.CurTime + ValveTime;
    }

    private void OnValveSignal(Entity<VgValveComponent> ent, ref VgAtmosSignalEvent args)
    {
        if (!ent.Comp.Digital)
            return;
        var d = args.Data;
        switch (d.GetValueOrDefault("command"))
        {
            case "valve_open":
                ToggleValve(ent, true);
                break;
            case "valve_close":
                ToggleValve(ent, false);
                break;
            case "valve_set" when Has(d, "state", out var state):
                ToggleValve(ent, state != 0);
                break;
            case "valve_toggle":
                ToggleValve(ent);
                break;
        }
    }

    private void OnTValveInit(Entity<VgTValveComponent> ent, ref MapInitEvent args)
    {
        ApplyTValve(ent);
    }

    private void ApplyTValve(Entity<VgTValveComponent> ent)
    {
        // Ports: 1 behind, 2 the side, 3 ahead. Straight joins 1 and 3, switched 1 and 2.
        Atmos(ent).Groups = ent.Comp.Side ? [0, 0, 2] : [0, 1, 0];
        SetIcon(ent, $"{TValvePrefix(ent)}{(ent.Comp.Side ? 1 : 0)}");
        _nets.MarkDirty(ent);
    }

    private string TValvePrefix(Entity<VgTValveComponent> ent)
    {
        return Atmos(ent).Shape == VgAtmosShape.TrinaryMirrored ? "tvalvem" : "tvalve";
    }

    private void OnTValveActivate(Entity<VgTValveComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        ToggleTValve(ent);
    }

    public void ToggleTValve(Entity<VgTValveComponent> ent, bool? side = null)
    {
        var target = side ?? !ent.Comp.Side;
        if (ent.Comp.TurnAt != null || target == ent.Comp.Side)
            return;
        if (ent.Comp.Digital && !Powered(ent))
            return;
        SetIcon(ent, $"{TValvePrefix(ent)}{(ent.Comp.Side ? 1 : 0)}{(ent.Comp.Side ? 0 : 1)}");
        ent.Comp.TurnAt = _timing.CurTime + ValveTime;
    }

    private void OnTValveSignal(Entity<VgTValveComponent> ent, ref VgAtmosSignalEvent args)
    {
        if (!ent.Comp.Digital)
            return;
        var d = args.Data;
        switch (d.GetValueOrDefault("command"))
        {
            case "valve_open":
                ToggleTValve(ent, true);
                break;
            case "valve_close":
                ToggleTValve(ent, false);
                break;
            case "valve_set" when Has(d, "state", out var state):
                ToggleTValve(ent, state != 0);
                break;
            case "valve_toggle":
                ToggleTValve(ent);
                break;
        }
    }

    private void UpdateValves()
    {
        var now = _timing.CurTime;
        var valves = EntityQueryEnumerator<VgValveComponent>();
        while (valves.MoveNext(out var uid, out var valve))
        {
            if (valve.TurnAt is not { } at || now < at)
                continue;
            valve.TurnAt = null;
            valve.Open = !valve.Open;
            ApplyValve((uid, valve));
        }
        var tvalves = EntityQueryEnumerator<VgTValveComponent>();
        while (tvalves.MoveNext(out var uid, out var valve))
        {
            if (valve.TurnAt is not { } at || now < at)
                continue;
            valve.TurnAt = null;
            valve.Side = !valve.Side;
            ApplyTValve((uid, valve));
        }
    }

    #endregion

    #region Filters and mixers

    private void OnFilterProcess(Entity<VgGasFilterComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var atmos = Atmos(ent);
        var mirrored = atmos.Shape == VgAtmosShape.TrinaryMirrored ? "m" : "";
        var all = Node(ent, 0) && Node(ent, 1) && Node(ent, 2);
        if (!all)
            c.On = false;
        var powered = Powered(ent);
        SetIcon(ent, $"hintact{mirrored}_{(powered && c.On ? "on" : "off")}");
        if (!c.On || !powered)
            return;

        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        var air3 = atmos.Air[2];
        var delta = c.Target - air3.Pressure;
        var filteredDelta = c.Target - air2.Pressure;
        if (delta <= 0.01f || filteredDelta <= 0.01f || air1.Temperature <= 0 && air3.Temperature <= 0)
            return;
        var temperature = air1.Temperature > 0 ? air1.Temperature : air3.Temperature;
        var removed = air1.Remove(delta * OutputVolume(ent, 2) / (temperature * Atmospherics.R));
        var filtered = new GasMixture { Temperature = removed.Temperature };
        if (c.Filtered is { } gas)
        {
            filtered.AdjustMoles(gas, removed.GetMoles(gas));
            removed.SetMoles(gas, 0);
        }
        _atmos.Merge(air2, filtered);
        _atmos.Merge(air3, removed);
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
        _nets.Touch(ent, 2);
    }

    private void OnMixerProcess(Entity<VgGasMixerComponent> ent, ref VgPipeProcessEvent args)
    {
        var c = ent.Comp;
        var atmos = Atmos(ent);
        var mirrored = atmos.Shape == VgAtmosShape.TrinaryMirrored ? "m" : "";
        if (!(Node(ent, 0) && Node(ent, 1) && Node(ent, 2)))
            c.On = false;
        var powered = Powered(ent);
        SetIcon(ent, $"intact{mirrored}_{(powered && c.On ? "on" : "off")}");
        if (!c.On || !powered)
            return;

        var air1 = atmos.Air[0];
        var air2 = atmos.Air[1];
        var air3 = atmos.Air[2];
        var delta = c.Target - air3.Pressure;
        if (delta <= 0.01f || !(air1.Temperature > 0 && air2.Temperature > 0 || air3.Temperature > 0))
            return;
        var volume = OutputVolume(ent, 2);
        var temperature1 = air1.Temperature > 0 ? air1.Temperature : air3.Temperature;
        var temperature2 = air2.Temperature > 0 ? air2.Temperature : air3.Temperature;
        var moles1 = c.Node1 * delta * volume / (temperature1 * Atmospherics.R);
        var moles2 = (1 - c.Node1) * delta * volume / (temperature2 * Atmospherics.R);
        if (air1.TotalMoles < moles1 || air2.TotalMoles < moles2)
        {
            if (moles1 <= 0 || moles2 <= 0)
                return;
            var ratio = MathF.Min(air1.TotalMoles / moles1, air2.TotalMoles / moles2);
            moles1 *= ratio;
            moles2 *= ratio;
        }
        Move(air1, air3, moles1);
        Move(air2, air3, moles2);
        _nets.Touch(ent, 0);
        _nets.Touch(ent, 1);
        _nets.Touch(ent, 2);
    }

    #endregion
}

/// <summary>Asks a portable for the air it would put on a connector.</summary>
[ByRefEvent]
public record struct VgPortableAirEvent(GasMixture? Air = null);
