using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Unary.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.NodeContainer.NodeGroups;
using Content.Server.NodeContainer.Nodes;
using Content.Shared._VG.Atmos;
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
    [Dependency] private UserInterfaceSystem _ui = default!;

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
        SubscribeLocalEvent<VgPortablePumpComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateUi((uid, comp)));
        SubscribeLocalEvent<VgPortablePumpComponent, VgPortablePumpPowerMessage>(OnPower);
        SubscribeLocalEvent<VgPortablePumpComponent, VgPortablePumpDirectionMessage>(OnDirection);
        SubscribeLocalEvent<VgPortablePumpComponent, VgPortablePumpAdjustMessage>(OnAdjust);
        SubscribeLocalEvent<VgPortablePumpComponent, VgPortablePumpEjectMessage>(OnEject);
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
        if (!_ui.IsUiOpen(ent.Owner, VgPortablePumpUiKey.Key))
            return;
        var tank = ent.Comp.TankSlot.Item;
        var tankAir = HoldingAir(ent);
        _ui.SetUiState(ent.Owner, VgPortablePumpUiKey.Key, new VgPortablePumpState(
            ent.Comp.On,
            ent.Comp.Out,
            ent.Comp.TargetPressure,
            ent.Comp.MaxPressure,
            MathF.Max(0, ent.Comp.Air.Pressure),
            OnPort(ent),
            tank == null ? null : Name(tank.Value),
            MathF.Max(0, tankAir?.Pressure ?? 0)));
    }

    private void OnPower(Entity<VgPortablePumpComponent> ent, ref VgPortablePumpPowerMessage args)
    {
        ent.Comp.On = !ent.Comp.On;
        UpdateAppearance(ent);
        UpdateUi(ent);
    }

    private void OnDirection(Entity<VgPortablePumpComponent> ent, ref VgPortablePumpDirectionMessage args)
    {
        ent.Comp.Out = !ent.Comp.Out;
        UpdateUi(ent);
    }

    private void OnAdjust(Entity<VgPortablePumpComponent> ent, ref VgPortablePumpAdjustMessage args)
    {
        if (!float.IsFinite(args.Diff))
            return;
        ent.Comp.TargetPressure = Math.Clamp(ent.Comp.TargetPressure + args.Diff, 0, ent.Comp.MaxPressure);
        UpdateUi(ent);
    }

    private void OnEject(Entity<VgPortablePumpComponent> ent, ref VgPortablePumpEjectMessage args)
    {
        _slots.TryEjectToHands(ent, ent.Comp.TankSlot, args.Actor, excludeUserAudio: true);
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
