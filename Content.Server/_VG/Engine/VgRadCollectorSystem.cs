// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Tools;
using Content.Server.Atmos.Components;
using Content.Shared.NodeContainer;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Nodes;
using Content.Server.Power.Components;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's radiation collectors (collector.dm). Bolted down with a wrench (it joins the wire under it), a plasma tank
///     put in and switched on by hand, each singularity pulse within 15 tiles makes it plasma moles × pulse × 3.5 W,
///     given to the wire over the next 2 s; it burns 0.0035 moles of plasma every 2 s while on and throws the tank out
///     when it's dry. A crowbar takes the tank out; an ID with engineering access locks the controls while it runs; a
///     multitool or gas analyzer reads its output.
/// </summary>
public sealed class VgRadCollectorSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private NodeGroupSystem _nodeGroups = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>vg13 receive_pulse(): watts per mole of plasma per unit of pulse.</summary>
    private const float PowerPerMole = 3.5f;
    private const float DrainPerTick = 0.001f;
    private static readonly string[] PlasmaTanks = { "VgTankPlasma", "SS14PlasmaTank" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgRadCollectorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgRadCollectorComponent, ActivateInWorldEvent>(OnInteractHand);
        SubscribeLocalEvent<VgRadCollectorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgRadCollectorComponent, VgWrenchAttemptEvent>(OnWrenchAttempt);
        SubscribeLocalEvent<VgRadCollectorComponent, VgWrenchStateChangedEvent>(OnWrenchState);
        SubscribeLocalEvent<VgRadCollectorComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnMapInit(Entity<VgRadCollectorComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        _container.EnsureContainer<ContainerSlot>(ent, VgRadCollectorComponent.TankSlot);
        UpdateNode(ent, Transform(ent).Anchored);
        UpdateIcon(ent);
    }

    private EntityUid? Tank(EntityUid uid)
    {
        return _container.TryGetContainer(uid, VgRadCollectorComponent.TankSlot, out var slot)
            ? slot.ContainedEntities.FirstOrDefault() is { Valid: true } tank ? tank : null
            : null;
    }

    private float Plasma(EntityUid tank)
    {
        return TryComp<GasTankComponent>(tank, out var gas) ? gas.Air.GetMoles(Gas.Plasma) : 0;
    }

    /// <summary>vg13 attack_hand(): switches it on or off, once bolted down, unless locked.</summary>
    private void OnInteractHand(Entity<VgRadCollectorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !Transform(ent).Anchored)
            return;
        args.Handled = true;
        var user = args.User;
        if (ent.Comp.Locked)
        {
            _vgPopup.Self(user, Loc.GetString("vg-rad-collector-locked"), null);
            return;
        }

        TogglePower(ent);
        var on = ent.Comp.Active ? "on" : "off";
        _vgPopup.Visible(user, Loc.GetString("vg-rad-collector-toggle", ("user", user), ("target", ent), ("state", on)),
            Loc.GetString("vg-rad-collector-toggle-self", ("target", ent), ("state", on)), null);
        Log.Info($"{ToPrettyString(user)} turned {ToPrettyString(ent)} {on}.");
    }

    /// <summary>vg13 attackby(): readings, the tank, the crowbar and the ID lock.</summary>
    private void OnInteractUsing(Entity<VgRadCollectorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var used = args.Used;

        if (_tool.Is(used, "Pulsing") || HasComp<GasAnalyzerComponent>(used))
        {
            args.Handled = true;
            _vgPopup.Self(user, ent.Comp.Active
                ? Loc.GetString("vg-rad-collector-reading", ("tool", used), ("watts", FormatWatts(ent.Comp.TotalLastCycle)))
                : Loc.GetString("vg-rad-collector-reading-off", ("tool", used)), null);
            return;
        }

        if (IsPlasmaTank(used))
        {
            args.Handled = true;
            if (!Transform(ent).Anchored)
            {
                _vgPopup.Self(user, Loc.GetString("vg-rad-collector-secure-first", ("target", ent)), null);
                return;
            }
            if (Tank(ent) != null)
            {
                _vgPopup.Self(user, Loc.GetString("vg-rad-collector-has-tank"), null);
                return;
            }
            var slot = _container.EnsureContainer<ContainerSlot>(ent, VgRadCollectorComponent.TankSlot);
            if (_hands.TryDrop(user, used) && _container.Insert(used, slot))
                UpdateIcon(ent);
            return;
        }

        if (_tool.Is(used, VgToolUseSystem.Crowbar))
        {
            if (Tank(ent) == null || ent.Comp.Locked)
                return;
            args.Handled = true;
            Eject(ent);
            return;
        }

        if (HasComp<IdCardComponent>(used) || HasComp<PdaComponent>(used))
        {
            args.Handled = true;
            if (!_access.IsAllowed(user, ent))
            {
                _vgPopup.Self(user, Loc.GetString("vg-rad-collector-denied"), null);
                return;
            }
            if (ent.Comp.Active)
            {
                ent.Comp.Locked = !ent.Comp.Locked;
                _vgPopup.Self(user, Loc.GetString(ent.Comp.Locked ? "vg-rad-collector-now-locked" : "vg-rad-collector-now-unlocked"), null);
            }
            else
            {
                ent.Comp.Locked = false;
                _vgPopup.Self(user, Loc.GetString("vg-rad-collector-lock-active", ("target", ent)), null);
            }
        }
    }

    private bool IsPlasmaTank(EntityUid uid)
    {
        if (!HasComp<GasTankComponent>(uid) || MetaData(uid).EntityPrototype is not { } proto)
            return false;
        return _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => PlasmaTanks.Contains(p.ID));
    }

    /// <summary>vg13 wrenchAnchor(): not with a tank in.</summary>
    private void OnWrenchAttempt(Entity<VgRadCollectorComponent> ent, ref VgWrenchAttemptEvent args)
    {
        if (Tank(ent) == null)
            return;
        args.Cancelled = true;
        args.Reason = Loc.GetString("vg-rad-collector-remove-tank");
    }

    /// <summary>vg13 connect_to_network() and disconnect_from_network().</summary>
    private void OnWrenchState(Entity<VgRadCollectorComponent> ent, ref VgWrenchStateChangedEvent args)
    {
        UpdateNode(ent, args.NewState > 0);
        if (args.NewState == 0)
        {
            ent.Comp.LastPower = 0;
            SetSupply(ent, 0);
        }
    }

    private void UpdateNode(EntityUid uid, bool connected)
    {
        if (!TryComp<NodeContainerComponent>(uid, out var nodes) || !nodes.Nodes.TryGetValue("output", out var node) ||
            node is not CableDeviceNode device)
        {
            Log.Error($"{ToPrettyString(uid)}: a radiation collector with no output node.");
            return;
        }
        if (device.Enabled == connected)
            return;
        device.Enabled = connected;
        _nodeGroups.QueueReflood(device);
    }

    private void OnShutdown(Entity<VgRadCollectorComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            Eject(ent);
    }

    /// <summary>vg13 eject(): the tank out on the floor, the lock off, and it stops.</summary>
    private void Eject(Entity<VgRadCollectorComponent> ent)
    {
        ent.Comp.Locked = false;
        ent.Comp.TotalLastCycle = 0;
        SetSupply(ent, 0);
        if (Tank(ent) is not { } tank)
            return;

        _container.TryRemoveFromContainer(tank);
        _transform.DropNextTo(tank, ent.Owner);
        if (ent.Comp.Active)
            TogglePower(ent);
        else
            UpdateIcon(ent);
    }

    /// <summary>vg13 toggle_power().</summary>
    private void TogglePower(Entity<VgRadCollectorComponent> ent)
    {
        ent.Comp.Active = !ent.Comp.Active;
        if (!ent.Comp.Active)
        {
            ent.Comp.TotalLastCycle = 0;
            SetSupply(ent, 0);
        }
        UpdateIcon(ent);
    }

    private void UpdateIcon(Entity<VgRadCollectorComponent> ent)
    {
        _appearance.SetData(ent, VgRadCollectorVisuals.Active, ent.Comp.Active);
        _appearance.SetData(ent, VgRadCollectorVisuals.Tank, Tank(ent) != null);
    }

    private void SetSupply(EntityUid uid, float watts)
    {
        if (TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = watts;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgRadCollectorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 rad_collector/process(): what it gathered goes on the wire; dry, the tank comes out.</summary>
    private void Process(Entity<VgRadCollectorComponent> ent)
    {
        if (Tank(ent) is not { } tank)
            return;

        ent.Comp.TotalLastCycle = ent.Comp.LastPower;
        ent.Comp.LastPower = 0;
        SetSupply(ent, ent.Comp.Active ? ent.Comp.TotalLastCycle : 0);

        if (Plasma(tank) <= 0)
        {
            Log.Info($"{ToPrettyString(ent)} is out of fuel.");
            Eject(ent);
        }
        else if (ent.Comp.Active && TryComp<GasTankComponent>(tank, out var gas))
        {
            gas.Air.AdjustMoles(Gas.Plasma, -DrainPerTick * ent.Comp.DrainRatio);
        }
    }

    /// <summary>
    ///     vg13 emitted_harvestable_radiation(): every collector within <paramref name="range"/> tiles (on any grid of
    ///     the map) takes the pulse: plasma moles × pulse × 3.5 W, if it has a tank and is on.
    /// </summary>
    public void Pulse(MapCoordinates centre, float power, int range)
    {
        var query = EntityQueryEnumerator<VgRadCollectorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.Active || xform.MapID != centre.MapId || Tank(uid) is not { } tank)
                continue;
            var d = _transform.GetWorldPosition(xform) - centre.Position;
            if (MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)) > range + 0.5f)
                continue;
            comp.LastPower += Plasma(tank) * power * PowerPerMole;
        }
    }

    /// <summary>vg13 format_watts().</summary>
    public static string FormatWatts(float watts)
    {
        return watts switch
        {
            >= 1e9f => $"{Math.Round(watts / 1e9f, 2)} GW",
            >= 1e6f => $"{Math.Round(watts / 1e6f, 2)} MW",
            >= 1e3f => $"{Math.Round(watts / 1e3f, 2)} kW",
            _ => $"{Math.Round(watts, 2)} W",
        };
    }
}
