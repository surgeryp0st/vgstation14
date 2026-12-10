using Content.Server._VG.NanoUI;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Security;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's gas turbine (code/modules/power/turbine.dm). The compressor faces the tile it draws from and the turbine
///     stands behind it facing the tile it vents to. Every 2 s, with its starter on, the compressor takes a tenth of a
///     tile's air from in front of it into itself (its starter, on 2800 W, spins it up to 1000 RPM); the turbine spins
///     it to (temperature x moles / 4) RPM, puts (RPM / 20000)^0.8 x 20000 W on the HV wire and lets the gas out
///     ahead of it, more the faster it spins. The turbine's window and the control computer with the compressor's
///     ID tag switch the starter; the computer also opens and closes the vent blast doors with its ID tag.
/// </summary>
public sealed partial class VgTurbineSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);

    /// <summary>vg13 COMPFRICTION.</summary>
    private const float Friction = 5e5f;

    /// <summary>vg13 COMPSTARTERLOAD.</summary>
    private const float StarterLoad = 2800;

    /// <summary>vg13 TURBGENQ and TURBGENG.</summary>
    private const float GenQ = 20000, GenG = 0.8f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgCompressorComponent, MapInitEvent>(OnCompressorInit);
        SubscribeLocalEvent<VgTurbineComponent, ActivateInWorldEvent>(OnTurbineActivate);
        SubscribeLocalEvent<VgTurbineComponent, VgNanoDataEvent>(OnTurbineData);
        SubscribeLocalEvent<VgTurbineComponent, VgNanoActionEvent>(OnTurbineAction);
        SubscribeLocalEvent<VgTurbineComputerComponent, VgNanoDataEvent>(OnComputerData);
        SubscribeLocalEvent<VgTurbineComputerComponent, VgNanoActionEvent>(OnComputerAction);
    }

    private void OnCompressorInit(Entity<VgCompressorComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        SetLoad(ent);
    }

    #region Linking

    /// <summary>The tile <paramref name="uid"/> faces, steps ahead (negative: behind).</summary>
    private (EntityUid Grid, MapGridComponent Comp, Vector2i Tile)? Ahead(EntityUid uid, int steps)
    {
        var xform = Transform(uid);
        if (!xform.Anchored || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        var tile = _maps.TileIndicesFor(grid, gridComp, xform.Coordinates) + xform.LocalRotation.GetCardinalDir().ToIntVec() * steps;
        return (grid, gridComp, tile);
    }

    /// <summary>vg13: the compressor's turbine is on the tile behind it, and the turbine's compressor behind it.</summary>
    private EntityUid? Behind<T>(EntityUid uid) where T : IComponent
    {
        if (Ahead(uid, -1) is not { } at)
            return null;
        foreach (var other in _maps.GetAnchoredEntities(at.Grid, at.Comp, at.Tile))
        {
            if (HasComp<T>(other))
                return other;
        }
        return null;
    }

    public EntityUid? Turbine(EntityUid compressor) => Behind<VgTurbineComponent>(compressor);

    public Entity<VgCompressorComponent>? Compressor(EntityUid turbine)
        => Behind<VgCompressorComponent>(turbine) is { } c && TryComp<VgCompressorComponent>(c, out var comp) ? (c, comp) : null;

    /// <summary>vg13 turbine_computer New(): the compressor whose comp_id is its id_tag.</summary>
    private Entity<VgCompressorComponent>? Linked(EntityUid computer)
    {
        var tag = CompOrNull<VgIdTagComponent>(computer)?.IdTag;
        if (string.IsNullOrEmpty(tag))
            return null;
        var query = EntityQueryEnumerator<VgCompressorComponent, VgIdTagComponent>();
        while (query.MoveNext(out var uid, out var comp, out var id))
        {
            if (id.IdTag == tag)
                return (uid, comp);
        }
        return null;
    }

    private GasMixture? AirAhead(EntityUid uid)
    {
        if (Ahead(uid, 1) is not { } at)
            return null;
        return _atmos.GetTileMixture((at.Grid, null, null), (Transform(uid).MapUid ?? EntityUid.Invalid, null), at.Tile, true);
    }

    #endregion

    #region Processing

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgCompressorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            ProcessCompressor((uid, comp));
            if (Turbine(uid) is { } turbine && TryComp<VgTurbineComponent>(turbine, out var turbineComp))
                ProcessTurbine((turbine, turbineComp), (uid, comp));
        }
    }

    /// <summary>vg13 compressor process().</summary>
    private void ProcessCompressor(Entity<VgCompressorComponent> ent)
    {
        var c = ent.Comp;
        if (!c.Starter || Turbine(ent) == null)
            return;
        c.Rpm = 0.9f * c.Rpm + 0.1f * c.RpmTarget;
        if (AirAhead(ent) is { Immutable: false } environment)
            _atmos.Merge(c.Gas, environment.RemoveVolume(Atmospherics.CellVolume / 10));

        c.Rpm = MathF.Max(0, c.Rpm - c.Rpm * c.Rpm / Friction);

        if (_power.IsPowered(ent.Owner))
        {
            if (c.Rpm < 1000)
                c.RpmTarget = 1000;
        }
        else if (c.Rpm < 1000)
        {
            c.RpmTarget = 0;
        }

        var spin = c.Rpm > 50000 ? 4 : c.Rpm > 10000 ? 3 : c.Rpm > 2000 ? 2 : c.Rpm > 500 ? 1 : 0;
        _appearance.SetData(ent, VgTurbineVisuals.Spin, spin);
    }

    /// <summary>vg13 turbine process().</summary>
    private void ProcessTurbine(Entity<VgTurbineComponent> ent, Entity<VgCompressorComponent> compressor)
    {
        var c = compressor.Comp;
        if (Compressor(ent)?.Owner != compressor.Owner || !c.Starter)
        {
            SetSupply(ent, 0);
            return;
        }

        ent.Comp.LastGen = MathF.Pow(c.Rpm / GenQ, GenG) * GenQ;
        SetSupply(ent, ent.Comp.LastGen);

        var newRpm = MathF.Max(0, c.Gas.Temperature * c.Gas.TotalMoles / 4);
        if (newRpm > 1000)
            c.RpmTarget = newRpm;

        if (c.Gas.TotalMoles > 0)
        {
            var amount = MathF.Min(c.Gas.TotalMoles, (c.Rpm + 100) / 35000 * c.Capacity);
            var removed = c.Gas.Remove(amount);
            if (AirAhead(ent) is { Immutable: false } outside)
                _atmos.Merge(outside, removed);
        }

        _appearance.SetData(ent, VgTurbineVisuals.Spin, ent.Comp.LastGen > 100 ? 1 : 0);
    }

    private void SetSupply(EntityUid uid, float watts)
    {
        if (TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = watts;
        else
            Log.Error($"{ToPrettyString(uid)}: a gas turbine with no power supplier.");
    }

    private void SetLoad(Entity<VgCompressorComponent> ent)
    {
        if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            _power.SetLoad((ent, receiver), ent.Comp.Starter ? StarterLoad : 0);
        else
            Log.Error($"{ToPrettyString(ent)}: a compressor with no power receiver.");
    }

    public void ToggleStarter(Entity<VgCompressorComponent> ent)
    {
        ent.Comp.Starter = !ent.Comp.Starter;
        SetLoad(ent);
    }

    #endregion

    #region Windows

    /// <summary>vg13 turbine interact(): its own window, from next to it.</summary>
    private void OnTurbineActivate(Entity<VgTurbineComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private void OnTurbineData(Entity<VgTurbineComponent> ent, ref VgNanoDataEvent args)
    {
        var compressor = Compressor(ent);
        args.Data = new
        {
            Power = MathF.Round(ent.Comp.LastGen),
            Rpm = MathF.Round(compressor?.Comp.Rpm ?? 0),
            Starter = compressor?.Comp.Starter ?? false,
        };
    }

    private void OnTurbineAction(Entity<VgTurbineComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "starter" && Compressor(ent) is { } compressor)
            ToggleStarter(compressor);
    }

    private void OnComputerData(Entity<VgTurbineComputerComponent> ent, ref VgNanoDataEvent args)
    {
        var compressor = Linked(ent);
        var turbine = compressor is { } c && Turbine(c) is { } t ? CompOrNull<VgTurbineComponent>(t) : null;
        args.Data = new
        {
            Linked = compressor != null,
            Starter = compressor?.Comp.Starter ?? false,
            Rpm = compressor?.Comp.Rpm ?? 0,
            Power = turbine?.LastGen ?? 0,
            Temperature = compressor?.Comp.Gas.Temperature ?? 0,
            Doors = ent.Comp.DoorsOpen,
        };
    }

    private void OnComputerAction(Entity<VgTurbineComputerComponent> ent, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "starter" when Linked(ent) is { } compressor:
                ToggleStarter(compressor);
                break;
            case "doors":
                ToggleDoors(ent);
                break;
        }
    }

    /// <summary>vg13: the poddoors with the computer's id_tag open, or close.</summary>
    private void ToggleDoors(Entity<VgTurbineComputerComponent> ent)
    {
        var tag = CompOrNull<VgIdTagComponent>(ent)?.IdTag;
        var open = !ent.Comp.DoorsOpen;
        ent.Comp.DoorsOpen = open;
        if (string.IsNullOrEmpty(tag))
            return;
        var query = EntityQueryEnumerator<VgIdTagComponent, DoorComponent>();
        while (query.MoveNext(out var uid, out var id, out var door))
        {
            if (id.IdTag != tag || HasComp<AirlockComponent>(uid))
                continue;
            if (open)
                _doors.TryOpen(uid, door);
            else
                _doors.TryClose(uid, door);
        }
    }

    #endregion
}
