using Content.Server._VG.VGUI;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._VG.Atmos;
using Content.Shared._VG.VGUI;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Destructible;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;

namespace Content.Server._VG.Atmos;

/// <summary>vg13 portable air pumps. See <see cref="VgPortablePumpComponent"/>.</summary>
public sealed partial class VgPortablePumpSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GasCanisterSystem _canister = default!;
    [Dependency] private GasPortableSystem _portable = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private NodeContainerSystem _nodes = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgUiSystem _vgui = default!;

    /// <summary>vg13's machinery tick.</summary>
    private const float ProcessInterval = 2f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPortablePumpComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgPortablePumpComponent, AtmosDeviceUpdateEvent>(OnDeviceUpdate);
        SubscribeLocalEvent<VgPortablePumpComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<VgPortablePumpComponent, EntInsertedIntoContainerMessage>(OnTankChanged);
        SubscribeLocalEvent<VgPortablePumpComponent, EntRemovedFromContainerMessage>(OnTankChanged);
        SubscribeLocalEvent<VgPortablePumpComponent, DestructionEventArgs>(OnDestroyed);
        SubscribeLocalEvent<VgPortablePumpComponent, GasAnalyzerScanEvent>(OnAnalyzed);
        SubscribeLocalEvent<VgPortablePumpComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgPortablePumpComponent, VgUiActionEvent>(OnVgUiAction);
    }

    /// <summary>vg13 initialize(): a pump placed on a connector port connects to it.</summary>
    private void OnMapInit(Entity<VgPortablePumpComponent> ent, ref MapInitEvent args)
    {
        var xform = Transform(ent);
        if (!xform.Anchored && _portable.FindGasPortIn(xform.GridUid, xform.Coordinates, out _))
            _transform.AnchorEntity(ent, xform);
        UpdateAppearance(ent);
    }

    private void OnAnchorChanged(Entity<VgPortablePumpComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateAppearance(ent);
        UpdateUi(ent);
    }

    private void OnTankChanged<T>(Entity<VgPortablePumpComponent> ent, ref T args)
    {
        UpdateAppearance(ent);
        UpdateUi(ent);
    }

    private void OnDeviceUpdate(Entity<VgPortablePumpComponent> ent, ref AtmosDeviceUpdateEvent args)
    {
        // On a connector port the pump's air is part of the pipe network's.
        if (IsConnected(ent, out var net))
            _canister.MixContainerWithPipeNet(ent.Comp.Air, net.Air);

        ent.Comp.Accumulator += args.dt;
        if (ent.Comp.Accumulator < ProcessInterval)
            return;
        ent.Comp.Accumulator -= ProcessInterval;

        if (ent.Comp.On)
        {
            var environment = HoldingAir(ent) ?? _atmos.GetContainingMixture(ent.Owner, args.Grid, args.Map, false, true);
            if (environment != null)
                Pump(ent.Comp, environment);
        }
        UpdateUi(ent);
    }

    /// <summary>vg13 process().</summary>
    public void Pump(VgPortablePumpComponent pump, GasMixture environment)
    {
        var air = pump.Air;
        if (pump.Out)
        {
            if (air.Temperature <= 0)
                return;
            var delta = pump.TargetPressure - environment.Pressure;
            var required = delta * environment.Volume / (air.Temperature * Atmospherics.R);
            // Capped at the throughput's litres at the pump's own pressure.
            var max = air.Pressure * pump.Throughput / (air.Temperature * Atmospherics.R);
            var moles = MathF.Min(required, max);
            if (moles > 0)
                _atmos.Merge(environment, air.Remove(moles));
        }
        else
        {
            if (environment.Temperature <= 0)
                return;
            var delta = pump.TargetPressure - air.Pressure;
            var moles = delta * air.Volume / (environment.Temperature * Atmospherics.R);
            if (moles > 0)
                _atmos.Merge(air, environment.Remove(moles));
        }
    }

    private GasMixture? HoldingAir(Entity<VgPortablePumpComponent> ent)
    {
        return ent.Comp.TankSlot.Item is { } tank && TryComp<GasTankComponent>(tank, out var gas) ? gas.Air : null;
    }

    private bool IsConnected(Entity<VgPortablePumpComponent> ent, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PipeNet? net)
    {
        net = null;
        if (!_nodes.TryGetNode(ent.Owner, ent.Comp.PortName, out PortablePipeNode? node) || !node.ConnectionsEnabled)
            return false;
        net = node.NodeGroup as PipeNet;
        return net != null;
    }

    private bool OnPort(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.Anchored && _portable.FindGasPortIn(xform.GridUid, xform.Coordinates, out _);
    }

    private void UpdateAppearance(Entity<VgPortablePumpComponent> ent)
    {
        _appearance.SetData(ent, VgPortablePumpVisuals.On, ent.Comp.On);
        _appearance.SetData(ent, VgPortablePumpVisuals.Tank, ent.Comp.TankSlot.Item != null);
        _appearance.SetData(ent, VgPortablePumpVisuals.Port, OnPort(ent));
    }

    private void UpdateUi(Entity<VgPortablePumpComponent> ent)
    {
        _vgui.Update(ent);
    }

    /// <summary>vg13 pump ui_interact()'s data, with its field names.</summary>
    private void OnVgUiData(Entity<VgPortablePumpComponent> ent, ref VgUiDataEvent args)
    {
        var data = new Dictionary<string, object?>
        {
            ["portConnected"] = OnPort(ent),
            ["tankPressure"] = MathF.Round(MathF.Max(0, ent.Comp.Air.Pressure)),
            ["targetpressure"] = MathF.Round(ent.Comp.TargetPressure),
            ["pump_dir"] = ent.Comp.Out,
            ["minpressure"] = 0,
            ["maxpressure"] = MathF.Round(ent.Comp.MaxPressure),
            ["on"] = ent.Comp.On,
            ["hasHoldingTank"] = ent.Comp.TankSlot.Item != null,
        };
        if (ent.Comp.TankSlot.Item is { } tank)
        {
            data["holdingTank"] = new Dictionary<string, object>
            {
                ["name"] = Name(tank),
                ["tankPressure"] = MathF.Round(MathF.Max(0, HoldingAir(ent)?.Pressure ?? 0)),
            };
        }
        args.Data = data;
    }

    /// <summary>vg13 pump Topic(): power, direction, remove_tank and pressure_adj.</summary>
    private void OnVgUiAction(Entity<VgPortablePumpComponent> ent, ref VgUiActionEvent args)
    {
        switch (args.Action)
        {
            case "power":
                ent.Comp.On = !ent.Comp.On;
                UpdateAppearance(ent);
                break;
            case "direction":
                ent.Comp.Out = !ent.Comp.Out;
                break;
            case "remove_tank":
                _slots.TryEjectToHands(ent, ent.Comp.TankSlot, args.Actor, excludeUserAudio: true);
                break;
            case "pressure_adj" when args.TryGetFloat("value", out var diff):
                ent.Comp.TargetPressure = Math.Clamp(ent.Comp.TargetPressure + diff, 0, ent.Comp.MaxPressure);
                break;
        }
    }

    /// <summary>Broken open, it lets its air out.</summary>
    private void OnDestroyed(Entity<VgPortablePumpComponent> ent, ref DestructionEventArgs args)
    {
        if (_atmos.GetContainingMixture(ent.Owner, false, true) is { } environment)
            _atmos.Merge(environment, ent.Comp.Air);
        ent.Comp.Air.Clear();
    }

    private void OnAnalyzed(Entity<VgPortablePumpComponent> ent, ref GasAnalyzerScanEvent args)
    {
        args.GasMixtures ??= new List<(string, GasMixture?)>();
        args.GasMixtures.Add((Name(ent), ent.Comp.Air));
    }
}
