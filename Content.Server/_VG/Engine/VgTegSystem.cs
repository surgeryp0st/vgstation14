using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Atmos.EntitySystems;
using Content.Server._VG.Atmos.Pipes;
using Content.Shared._VG.Atmos.Pipes;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's thermoelectric generator and circulators (generator.dm, circulator.dm). Each circulator passes gas from
///     its inlet pipe (behind it) to its outlet pipe (the way it faces) whenever the inlet is more than 10 kPa above
///     the outlet, as much as that difference would push through 200 L. Every 2 s the generator between two of them
///     (west and east facing north and south, or north and south facing east and west, all bolted down) exchanges
///     heat between the two flows: of the heat that moves, 35% warms the cold side and 65% × 0.3 becomes power on
///     the wire under it (more, up to three times, with lube in a running circulator). Its meter shows the output up
///     to 3 MW; its panel shows each circulator's flow and gases.
/// </summary>
public sealed class VgTegSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private VgPipeNetSystem _nets = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>vg13 max_power: where the meter tops out.</summary>
    private const float MaxPower = 3000000f;
    /// <summary>vg13 ADIABATIC_EXPONENT.</summary>
    private const float AdiabaticExponent = 0.667f;
    /// <summary>vg13 air1.volume and air2.volume of a binary device.</summary>
    private const float DeviceVolume = 200f;
    private const string Lube = "SpaceLube";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgTegComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgTegComponent, AnchorStateChangedEvent>(OnGeneratorAnchor);
        SubscribeLocalEvent<VgTegComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgTegComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgTegComponent, ComponentShutdown>(OnGeneratorShutdown);
        SubscribeLocalEvent<VgCirculatorComponent, MapInitEvent>(OnCirculatorMapInit);
        SubscribeLocalEvent<VgCirculatorComponent, AnchorStateChangedEvent>(OnCirculatorAnchor);
        SubscribeLocalEvent<VgCirculatorComponent, ComponentShutdown>(OnCirculatorShutdown);
        SubscribeLocalEvent<VgCirculatorComponent, ExaminedEvent>(OnCirculatorExamined);
    }

    private void OnMapInit(Entity<VgTegComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        Reconnect(ent);
    }

    private void OnCirculatorMapInit(Entity<VgCirculatorComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        ReconnectAround(ent);
        UpdateCirculatorIcon(ent);
    }

    private void OnGeneratorAnchor(Entity<VgTegComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Detaching && !TerminatingOrDeleted(ent))
            Reconnect(ent);
    }

    /// <summary>vg13 circulator wrenchAnchor(): the generators beside it look again.</summary>
    private void OnCirculatorAnchor(Entity<VgCirculatorComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Detaching || TerminatingOrDeleted(ent))
            return;
        if (ent.Comp.Generator is { } gen && TryComp<VgTegComponent>(gen, out var teg))
            Reconnect((gen, teg));
        ReconnectAround(ent);
        UpdateCirculatorIcon(ent);
    }

    private void OnGeneratorShutdown(Entity<VgTegComponent> ent, ref ComponentShutdown args)
    {
        foreach (var circ in new[] { ent.Comp.Circ1, ent.Comp.Circ2 })
        {
            if (TryComp<VgCirculatorComponent>(circ, out var comp) && comp.Generator == ent.Owner)
            {
                comp.Generator = null;
                if (!TerminatingOrDeleted(circ.Value))
                    UpdateCirculatorIcon((circ.Value, comp));
            }
        }
    }

    private void OnCirculatorShutdown(Entity<VgCirculatorComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Generator is { } gen && TryComp<VgTegComponent>(gen, out var teg) && !TerminatingOrDeleted(gen))
        {
            ent.Comp.Generator = null;
            Reconnect((gen, teg));
        }
    }

    /// <summary>vg13 circulator examine().</summary>
    private void OnCirculatorExamined(Entity<VgCirculatorComponent> ent, ref ExaminedEvent args)
    {
        var dir = Transform(ent).LocalRotation.GetCardinalDir();
        args.PushMarkup(Loc.GetString("vg-circulator-outlet", ("dir", dir.ToString().ToLowerInvariant())));
    }

    /// <summary>Generators beside a circulator look again for their circulators.</summary>
    private void ReconnectAround(EntityUid circ)
    {
        var xform = Transform(circ);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;
        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        foreach (var dir in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, here + dir.ToIntVec());
            while (anchored.MoveNext(out var e))
            {
                if (TryComp<VgTegComponent>(e.Value, out var teg))
                    Reconnect((e.Value, teg));
            }
        }
    }

    private EntityUid? CirculatorAt(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var e))
        {
            if (HasComp<VgCirculatorComponent>(e.Value))
                return e.Value;
        }
        return null;
    }

    /// <summary>
    ///     vg13 reconnect(): facing east or west, the circulators west (facing north) and east (facing south); facing
    ///     north or south, north (facing east) and south (facing west). Both or neither.
    /// </summary>
    public void Reconnect(Entity<VgTegComponent> ent)
    {
        foreach (var circ in new[] { ent.Comp.Circ1, ent.Comp.Circ2 })
        {
            if (TryComp<VgCirculatorComponent>(circ, out var comp) && comp.Generator == ent.Owner)
                comp.Generator = null;
        }
        ent.Comp.Circ1 = ent.Comp.Circ2 = null;

        var xform = Transform(ent);
        if (xform.Anchored && xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
            var horizontal = xform.LocalRotation.GetCardinalDir() is Direction.East or Direction.West;
            var (side1, side2) = horizontal ? (Direction.West, Direction.East) : (Direction.North, Direction.South);
            var (face1, face2) = horizontal ? (Direction.North, Direction.South) : (Direction.East, Direction.West);

            var c1 = CirculatorAt((gridUid, grid), here + side1.ToIntVec());
            var c2 = CirculatorAt((gridUid, grid), here + side2.ToIntVec());
            if (c1 is { } a && c2 is { } b && Transform(a).Anchored && Transform(b).Anchored &&
                Transform(a).LocalRotation.GetCardinalDir() == face1 && Transform(b).LocalRotation.GetCardinalDir() == face2)
            {
                ent.Comp.Circ1 = a;
                ent.Comp.Circ2 = b;
                Comp<VgCirculatorComponent>(a).Generator = ent;
                Comp<VgCirculatorComponent>(b).Generator = ent;
            }
        }

        foreach (var circ in new[] { ent.Comp.Circ1, ent.Comp.Circ2 })
        {
            if (TryComp<VgCirculatorComponent>(circ, out var comp))
                UpdateCirculatorIcon((circ.Value, comp));
        }
        UpdateIcon(ent);
    }

    private bool Operable(Entity<VgTegComponent> ent)
    {
        return ent.Comp.Circ1 != null && ent.Comp.Circ2 != null && Transform(ent).Anchored;
    }

    private void UpdateIcon(Entity<VgTegComponent> ent)
    {
        _appearance.SetData(ent, VgTegVisuals.Operable, Operable(ent));
        _appearance.SetData(ent, VgTegVisuals.Level, ent.Comp.LastGenLevel);
    }

    /// <summary>The circulator's ports on vg13's pipe networks: in behind, out ahead (vg13 air1, air2).</summary>
    private (GasMixture Inlet, GasMixture Outlet)? Pipes(EntityUid circ)
    {
        if (!TryComp<VgAtmosComponent>(circ, out var atmos) || atmos.Air.Length < 2)
        {
            Log.Error($"{ToPrettyString(circ)}: a circulator without inlet and outlet ports.");
            return null;
        }
        return (atmos.Air[0], atmos.Air[1]);
    }

    /// <summary>
    ///     vg13 return_transfer_air(): with the inlet more than 10 kPa above the outlet, the moles that 5 kPa less than
    ///     the difference puts in 200 L come out of the inlet.
    /// </summary>
    private GasMixture? TransferAir(Entity<VgCirculatorComponent> ent)
    {
        if (!Transform(ent).Anchored || Pipes(ent) is not { } pipes)
            return null;

        var air1 = pipes.Inlet;
        var air2 = pipes.Outlet;
        var inPressure = air1.Pressure;
        ent.Comp.LastPressureDelta = MathF.Max(inPressure - air2.Pressure - 5, 0);

        GasMixture? removed = null;
        if (air1.Temperature > 0 && ent.Comp.LastPressureDelta > 5)
        {
            var delta = ent.Comp.LastPressureDelta;
            ent.Comp.RecentMoles = delta * DeviceVolume / (air1.Temperature * Atmospherics.R);
            ent.Comp.VolumeCapacityUsed = MathF.Min(delta / inPressure, 1);
            ent.Comp.StoredEnergy += 1 / AdiabaticExponent * MathF.Min(delta * DeviceVolume, inPressure * DeviceVolume) *
                                     (1 - MathF.Pow(ent.Comp.VolumeRatio, AdiabaticExponent)) * ent.Comp.KineticEfficiency;
            removed = air1.Remove(ent.Comp.RecentMoles);
            _nets.Touch(ent, 0);
            ent.Comp.LastTransfer = _timing.CurTime;
        }
        else
        {
            ent.Comp.RecentMoles = 0;
        }

        UpdateCirculatorIcon(ent);
        return removed;
    }

    /// <summary>vg13 pipenet_process() and process(): the heat exchange, every 2 s.</summary>
    private void ProcessGenerator(Entity<VgTegComponent> ent)
    {
        if (!Operable(ent) || ent.Comp.Circ1 is not { } c1 || ent.Comp.Circ2 is not { } c2 ||
            !TryComp<VgCirculatorComponent>(c1, out var circ1) || !TryComp<VgCirculatorComponent>(c2, out var circ2))
        {
            SetSupply(ent, 0);
            return;
        }

        var air1 = TransferAir((c1, circ1));
        var air2 = TransferAir((c2, circ2));

        if (air1 != null && air2 != null)
        {
            var cap1 = _atmos.GetHeatCapacity(air1, true);
            var cap2 = _atmos.GetHeatCapacity(air2, true);
            var deltaT = MathF.Abs(air2.Temperature - air1.Temperature);
            if (deltaT > 0 && cap1 > 0 && cap2 > 0)
            {
                var transfer = deltaT * cap2 * cap1 / (cap2 + cap1);
                var heat = transfer * (1 - ent.Comp.ThermalEfficiency);
                ent.Comp.LastGen = transfer * ent.Comp.ThermalEfficiency * 0.3f;

                // vg13: lubed circulators give more, up to three times at 33% flow.
                if (Lubed(c1))
                    ent.Comp.LastGen *= 1 + circ1.VolumeCapacityUsed * 100 / 16.5f;
                if (Lubed(c2))
                    ent.Comp.LastGen *= 1 + circ2.VolumeCapacityUsed * 100 / 16.5f;

                if (air2.Temperature > air1.Temperature)
                {
                    air2.Temperature -= transfer / cap2;
                    air1.Temperature += heat / cap1;
                }
                else
                {
                    air2.Temperature += heat / cap2;
                    air1.Temperature -= transfer / cap1;
                }
            }
        }

        if (air1 != null && Pipes(c1) is { } pipes1)
        {
            _atmos.Merge(pipes1.Outlet, air1);
            _nets.Touch(c1, 1);
        }
        if (air2 != null && Pipes(c2) is { } pipes2)
        {
            _atmos.Merge(pipes2.Outlet, air2);
            _nets.Touch(c2, 1);
        }

        var level = Math.Clamp((int) MathF.Round(11 * ent.Comp.LastGen / MaxPower), 0, 11);
        if (ent.Comp.LastGen > 100 && level == 0)
            level = 1;
        if (level != ent.Comp.LastGenLevel)
        {
            ent.Comp.LastGenLevel = level;
            UpdateIcon(ent);
        }

        // vg13 process(): add_avail(last_gen).
        SetSupply(ent, ent.Comp.LastGen);
    }

    private bool Lubed(EntityUid circ)
    {
        return _solutions.TryGetSolution(circ, VgCirculatorComponent.Solution, out _, out var solution) &&
               solution.GetTotalPrototypeQuantity(Lube) >= 1;
    }

    private void SetSupply(EntityUid uid, float watts)
    {
        if (TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = watts;
        else
            Log.Error($"{ToPrettyString(uid)}: a thermoelectric generator with no power supplier.");
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var generators = EntityQueryEnumerator<VgTegComponent>();
        while (generators.MoveNext(out var gen, out var teg))
        {
            if (now < teg.NextProcess)
                continue;
            teg.NextProcess = now + ProcessTime;
            ProcessGenerator((gen, teg));
        }

        var query = EntityQueryEnumerator<VgCirculatorComponent>();
        while (query.MoveNext(out var uid, out var circ))
        {
            if (now < circ.NextProcess)
                continue;
            circ.NextProcess = now + ProcessTime;
            ProcessCirculator((uid, circ), now);
        }
    }

    /// <summary>
    ///     vg13 circulator process(): the turbine's stored energy warms what's poured into it (a fifth at a time, up to
    ///     4500 K); idle 5 s, it stops turning.
    /// </summary>
    private void ProcessCirculator(Entity<VgCirculatorComponent> ent, TimeSpan now)
    {
        if (ent.Comp.StoredEnergy > 50 &&
            _solutions.TryGetSolution(ent.Owner, VgCirculatorComponent.Solution, out var soln, out var solution) &&
            solution.Volume > 0 && solution.Temperature < 4500)
        {
            var heat = ent.Comp.StoredEnergy / 5;
            _solutions.AddThermalEnergyClamped(soln.Value, heat, 0, 4500);
            ent.Comp.StoredEnergy -= heat;
        }

        if (ent.Comp.LastTransfer < now - TimeSpan.FromSeconds(5) && ent.Comp.RecentMoles != 0)
        {
            ent.Comp.RecentMoles = 0;
            UpdateCirculatorIcon(ent);
        }
    }

    /// <summary>vg13 circulator update_icon().</summary>
    private void UpdateCirculatorIcon(Entity<VgCirculatorComponent> ent)
    {
        var state = 1;
        if (ent.Comp.Generator == null)
            state = 0;
        else if (ent.Comp.LastPressureDelta > 0 && ent.Comp.RecentMoles > 0)
            state = ent.Comp.LastPressureDelta > 5 * Atmospherics.OneAtmosphere ? 3 : 2;
        _appearance.SetData(ent, VgCirculatorVisuals.State, state);
    }

    #region Panel

    /// <summary>vg13 attack_hand(): the generator's panel.</summary>
    private void OnActivate(Entity<VgTegComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    /// <summary>vg13 tgui_data() for TEG.tsx.</summary>
    private void OnNanoData(Entity<VgTegComponent> ent, ref VgNanoDataEvent args)
    {
        var vertical = Transform(ent).LocalRotation.GetCardinalDir() is Direction.North or Direction.South;
        var circulators = new List<object>();
        if (Reading(ent.Comp.Circ1, vertical ? "Top circulator" : "Left circulator") is { } first)
            circulators.Add(first);
        if (Reading(ent.Comp.Circ2, vertical ? "Bottom circulator" : "Right circulator") is { } second)
            circulators.Add(second);
        args.Data = new
        {
            Output = VgRadCollectorSystem.FormatWatts(ent.Comp.LastGen),
            Circulators = circulators,
        };
    }

    private object? Reading(EntityUid? circ, string title)
    {
        if (!TryComp<VgCirculatorComponent>(circ, out var comp) || Pipes(circ.Value) is not { } pipes)
            return null;
        return new
        {
            Title = title,
            Flow = (int) MathF.Round(comp.VolumeCapacityUsed * 100),
            InPressure = Math.Round(pipes.Inlet.Pressure, 1),
            InTemp = Math.Round(pipes.Inlet.Temperature, 1),
            OutPressure = Math.Round(pipes.Outlet.Pressure, 1),
            OutTemp = Math.Round(pipes.Outlet.Temperature, 1),
        };
    }

    #endregion
}
