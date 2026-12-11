using Content.Server._VG.Atmos.Pipes;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.Popups;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared._VG.Atmos.Pipes;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Atmos;

/// <summary>
///     vg13 meter (meter.dm): initialize() attaches it to the pipe on its turf; process() (every machinery tick, 2 s)
///     sets the dial from the pipe's pressure; status() is what clicking or examining it reads out. Without power the
///     dial reads zero and it says nothing; without a pipe it shows its error light.
/// </summary>
public sealed partial class VgMeterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgPipeNetSystem _nets = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMeterComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgMeterComponent, InteractHandEvent>(OnInteractHand);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgMeterComponent>();
        while (query.MoveNext(out var uid, out var meter))
        {
            if (now < meter.NextTick)
                continue;
            meter.NextTick = now + Tick;
            _appearance.SetData(uid, VgMeterVisuals.State, State((uid, meter)));
        }
    }

    private string State(Entity<VgMeterComponent> ent)
    {
        if (Air(ent) is not { } air)
            return "meterX";
        if (!_power.IsPowered(ent.Owner))
            return "meter0";
        return DialState(air.Pressure);
    }

    /// <summary>vg13 meter process(): the dial for a pressure.</summary>
    public static string DialState(float pressure)
    {
        const float atm = Atmospherics.OneAtmosphere;
        if (pressure <= 0.15f * atm)
            return "meter0";
        if (pressure <= 1.8f * atm)
            return $"meter1_{Math.Clamp(RoundByond(pressure / (atm * 0.3f) + 0.5f), 1, 6)}";
        if (pressure <= 30f * atm)
            return $"meter2_{Math.Clamp(RoundByond(pressure / (atm * 5f) - 0.35f) + 1, 1, 6)}";
        if (pressure <= 59f * atm)
            return $"meter3_{Math.Clamp(RoundByond(pressure / (atm * 5f) - 6f) + 1, 1, 6)}";
        return "meter4";
    }

    /// <summary>BYOND round(x): to the nearest whole number, halves up.</summary>
    private static int RoundByond(float x)
    {
        return (int) MathF.Floor(x + 0.5f);
    }

    /// <summary>The air in the pipe the meter sits on (vg13 target.return_air()), found on its tile.</summary>
    public GasMixture? Air(Entity<VgMeterComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;

        // vg13: the meter reads the pipe under it (its own layer's first).
        var anchored = _map.GetAnchoredEntities((grid, gridComp), _map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        GasMixture? found = null;
        while (anchored.MoveNext(out var other))
        {
            if (!TryComp<VgAtmosComponent>(other, out var pipe) || !pipe.Pipe || _nets.PipeAir(other.Value) is not { } air)
                continue;
            if (pipe.Layer == ent.Comp.Layer)
                return air;
            found ??= air;
        }
        return found ?? Ss14PipeAir(grid, gridComp, xform);
    }

    // Until the maps are converted to vg13's pipes: a meter mapped on an SS14 pipe reads it.
    private GasMixture? Ss14PipeAir(EntityUid grid, MapGridComponent gridComp, TransformComponent xform)
    {
        var anchored = _map.GetAnchoredEntities((grid, gridComp), _map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        while (anchored.MoveNext(out var other))
        {
            if (!TryComp<Content.Shared.NodeContainer.NodeContainerComponent>(other, out var nodes))
                continue;
            foreach (var node in nodes.Nodes.Values)
            {
                if (node is Content.Server.NodeContainer.Nodes.PipeNode { NodeGroup: not null } ss14)
                    return ss14.Air;
            }
        }
        return null;
    }

    private string Status(Entity<VgMeterComponent> ent)
    {
        if (Air(ent) is not { } air)
            return Loc.GetString("vg-meter-no-pipe");
        return Loc.GetString("vg-meter-status",
            ("pressure", MathF.Round(air.Pressure, 2)),
            ("kelvin", MathF.Round(air.Temperature, 1)),
            ("celsius", MathF.Round(air.Temperature - Atmospherics.T0C, 1)));
    }

    private void OnExamined(Entity<VgMeterComponent> ent, ref ExaminedEvent args)
    {
        if (_power.IsPowered(ent.Owner))
            args.PushMarkup(Status(ent));
    }

    private void OnInteractHand(Entity<VgMeterComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_power.IsPowered(ent.Owner))
            return;
        args.Handled = true;
        _vgPopup.Self(args.User, Status(ent), null);
    }
}
