// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Explosion;
using Content.Server._VG.NanoUI;
using Content.Server._VG.Tools;
using Content.Server.Administration;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Engine;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's antimatter engine (modules/power/antimatter/). The control unit, bolted down with a wrench, links the
///     reactor sections that join up to it through each other; a section with sections or the control unit all around
///     it is a core. A multitool deploys a packaged section beside the control unit or a linked section. With a fuel
///     jar in and switched on (it draws 1000 W from the area, 100 idle), every 2 s it puts its last output on the wire
///     and every 8 s injects fuel: (fuel / cores) × fuel × 20000 W. Injecting more than twice what the cores count for
///     damages them, and a core destroyed that way blows the control unit up. A section cut off from the control unit
///     melts, as does one hit too hard.
/// </summary>
public sealed class VgAntimatterSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>vg13 power_cycle_delay: machine ticks between injections.</summary>
    private const int PowerCycleDelay = 4;
    private const float IdleLoad = 100, ActiveLoad = 1000;
    private const string Shielding = "VgAmShielding";
    private const string Pulsing = "Pulsing";

    private static readonly SoundSpecifier InjectSound = new SoundPathSpecifier("/Audio/_VG/Effects/explosionsmallfar.ogg");
    private static readonly SoundSpecifier BangSound = new SoundPathSpecifier("/Audio/_VG/Effects/bang.ogg");
    private static readonly SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/_VG/Effects/fall.ogg");
    private static readonly SoundSpecifier StopSound = new SoundPathSpecifier("/Audio/_VG/Effects/fall2.ogg");
    private static readonly SoundSpecifier LoadSound = new SoundPathSpecifier("/Audio/_VG/Items/deconstruct.ogg");
    private static readonly SoundSpecifier EjectSound = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");
    private static readonly SoundSpecifier DeploySound = new SoundPathSpecifier("/Audio/_VG/Effects/sparks4.ogg");
    private static readonly SoundSpecifier HitSound = new SoundPathSpecifier("/Audio/_VG/Items/metal_impact.ogg");

    private static readonly Direction[] Cardinals = { Direction.North, Direction.South, Direction.East, Direction.West };
    private static readonly Direction[] AllDirs =
    {
        Direction.North, Direction.South, Direction.East, Direction.West,
        Direction.NorthEast, Direction.NorthWest, Direction.SouthEast, Direction.SouthWest,
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgAmControlComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgAmControlComponent, InteractUsingEvent>(OnControlInteractUsing);
        SubscribeLocalEvent<VgAmControlComponent, ActivateInWorldEvent>(OnControlActivate);
        SubscribeLocalEvent<VgAmControlComponent, VgNanoDataEvent>(OnNanoData);
        SubscribeLocalEvent<VgAmControlComponent, VgNanoActionEvent>(OnNanoAction);
        SubscribeLocalEvent<VgAmControlComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<VgAmControlComponent, DamageChangedEvent>(OnControlDamaged);
        SubscribeLocalEvent<VgAmControlComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<VgAmControlComponent, ComponentShutdown>(OnControlShutdown);
        SubscribeLocalEvent<VgAmShieldingComponent, DamageChangedEvent>(OnShieldingDamaged);
        SubscribeLocalEvent<VgAmShieldingComponent, ComponentShutdown>(OnShieldingShutdown);
        SubscribeLocalEvent<VgAmShieldingContainerComponent, InteractUsingEvent>(OnContainerInteractUsing);
        SubscribeLocalEvent<VgAmContainmentComponent, MapInitEvent>((uid, comp, _) => UpdateJarIcon((uid, comp)));
    }

    private void OnMapInit(Entity<VgAmControlComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
        _container.EnsureContainer<ContainerSlot>(ent, VgAmControlComponent.JarSlot);
        SetLoad(ent);
        // A mapped engine links its sections as it comes up.
        if (Transform(ent).Anchored)
            Rebuild(ent);
        UpdateIcon(ent);
    }

    private EntityUid? Jar(EntityUid control)
    {
        return _container.TryGetContainer(control, VgAmControlComponent.JarSlot, out var slot)
            ? slot.ContainedEntities.FirstOrDefault() is { Valid: true } jar ? jar : null
            : null;
    }

    #region Control unit

    /// <summary>vg13 attackby(): the wrench, a fuel jar, a heavy hit.</summary>
    private void OnControlInteractUsing(Entity<VgAmControlComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var user = args.User;
        var used = args.Used;
        var xform = Transform(ent);

        if (_tool.Is(used, VgToolUseSystem.Wrench))
        {
            args.Handled = true;
            if (!xform.Anchored)
            {
                if (!_transform.AnchorEntity(ent, xform))
                    return;
                _tool.Sound(used, user);
                _vgPopup.Visible(user, Loc.GetString("vg-am-control-secure", ("user", user), ("target", ent)),
                    Loc.GetString("vg-am-control-secure-self"), null);
                Rebuild(ent);
            }
            else if (ent.Comp.Shielding.Count == 0)
            {
                _transform.Unanchor(ent, xform);
                _tool.Sound(used, user);
                _vgPopup.Visible(user, Loc.GetString("vg-am-control-unsecure", ("user", user), ("target", ent)),
                    Loc.GetString("vg-am-control-unsecure-self"), null);
            }
            else
            {
                _vgPopup.Self(user, Loc.GetString("vg-am-control-linked", ("target", ent)), null);
            }
            SetLoad(ent);
            return;
        }

        if (TryComp<VgAmContainmentComponent>(used, out var jar))
        {
            args.Handled = true;
            if (Jar(ent) is { } loaded)
            {
                _vgPopup.Self(user, Loc.GetString("vg-am-control-has-jar", ("jar", loaded)), null);
                return;
            }
            var slot = _container.EnsureContainer<ContainerSlot>(ent, VgAmControlComponent.JarSlot);
            if (!_hands.TryDrop(user, used) || !_container.Insert(used, slot))
                return;
            _audio.PlayPvs(LoadSound, ent);
            _vgPopup.Visible(user, Loc.GetString("vg-am-control-load", ("user", user), ("jar", used), ("target", ent)),
                Loc.GetString("vg-am-control-load-self", ("jar", used)), null);
            UpdateIcon(ent);
            _nano.Update(ent);
        }
    }

    /// <summary>vg13 attack_hand(): the panel, once bolted down.</summary>
    private void OnControlActivate(Entity<VgAmControlComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !Transform(ent).Anchored)
            return;
        args.Handled = true;
        _nano.Open(ent, args.User);
    }

    private void OnNanoData(Entity<VgAmControlComponent> ent, ref VgNanoDataEvent args)
    {
        var c = ent.Comp;
        object? fuel = null;
        if (Jar(ent) is { } jarUid && TryComp<VgAmContainmentComponent>(jarUid, out var jar))
            fuel = new { Fuel = Math.Round(jar.Fuel), FuelMax = Math.Round(jar.FuelMax), Injecting = c.FuelInjection };
        args.Data = new
        {
            Active = c.Active,
            LinkedShields = c.Shielding.Count,
            LinkedCores = c.Cores.Count,
            Efficiency = c.CoreEfficiency,
            Stability = Math.Round(c.CoreStability),
            StoredPower = Math.Round(c.StoredPower),
            Fueljar = fuel,
        };
    }

    /// <summary>vg13 Topic().</summary>
    private void OnNanoAction(Entity<VgAmControlComponent> ent, ref VgNanoActionEvent args)
    {
        if (!_power.IsPowered(ent.Owner))
            return;
        var user = args.Actor;
        switch (args.Action)
        {
            case "togglestatus":
                TogglePower(ent);
                break;
            case "refreshicons":
                Rebuild(ent);
                break;
            case "ejectjar":
                if (Jar(ent) is { } jar)
                {
                    _container.TryRemoveFromContainer(jar);
                    _transform.DropNextTo(jar, ent.Owner);
                    _audio.PlayPvs(EjectSound, ent);
                    UpdateIcon(ent);
                }
                break;
            case "set_strength":
                if (!TryComp<ActorComponent>(user, out var actor))
                    return;
                args.NoUpdate = true;
                var control = ent.Owner;
                _dialog.OpenText(actor.PlayerSession, Name(control), Loc.GetString("vg-am-control-strength-prompt"),
                    ent.Comp.FuelInjection.ToString(), text =>
                    {
                        if (!TryComp<VgAmControlComponent>(control, out var comp) ||
                            !int.TryParse(text.Trim(), out var strength))
                        {
                            return;
                        }
                        comp.FuelInjection = Math.Max(1, strength);
                        _nano.Update(control);
                    });
                break;
            case "refreshstability":
                CheckCoreStability(ent);
                break;
        }
    }

    /// <summary>vg13 toggle_power().</summary>
    public void TogglePower(Entity<VgAmControlComponent> ent)
    {
        ent.Comp.Active = !ent.Comp.Active;
        _audio.PlayPvs(ent.Comp.Active ? StartSound : StopSound, ent);
        _vgPopup.Visible(ent, Loc.GetString(ent.Comp.Active ? "vg-am-control-starts" : "vg-am-control-stops",
            ("target", ent)), null, null);
        SetLoad(ent);
        if (!ent.Comp.Active)
            SetSupply(ent, 0);
        foreach (var core in ent.Comp.Cores)
            UpdateShieldingIcon(core);
        UpdateIcon(ent);
        _nano.Update(ent);
    }

    private void SetLoad(Entity<VgAmControlComponent> ent)
    {
        if (TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            _power.SetLoad((ent, receiver), ent.Comp.Active ? ActiveLoad : IdleLoad);
        else
            Log.Error($"{ToPrettyString(ent)}: an antimatter control unit with no power receiver.");
    }

    private void SetSupply(EntityUid uid, float watts)
    {
        if (TryComp<PowerSupplierComponent>(uid, out var supplier))
            supplier.MaxSupply = watts;
        else
            Log.Error($"{ToPrettyString(uid)}: an antimatter control unit with no power supplier.");
    }

    /// <summary>vg13 power_change(): without power it shuts down.</summary>
    private void OnPowerChanged(Entity<VgAmControlComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered && ent.Comp.Active)
            TogglePower(ent);
    }

    /// <summary>vg13 attackby() and ex_act(): a blow of 20 or more knocks half of it off its stability.</summary>
    private void OnControlDamaged(Entity<VgAmControlComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || !args.DamageIncreased)
            return;
        var hit = delta.GetTotal().Float();
        if (hit < 20)
            return;
        _audio.PlayPvs(HitSound, ent);
        ent.Comp.Stability -= hit / 2;
        if (ent.Comp.Stability <= 0)
            QueueDel(ent);
    }

    /// <summary>vg13 emp_act(): it shuts down and loses 15 to 30 stability.</summary>
    private void OnEmp(Entity<VgAmControlComponent> ent, ref EmpPulseEvent args)
    {
        if (ent.Comp.Active)
            TogglePower(ent);
        ent.Comp.Stability -= _random.Next(15, 31);
        if (ent.Comp.Stability <= 0)
            QueueDel(ent);
    }

    /// <summary>vg13 Destroy(): its sections and its jar go with it.</summary>
    private void OnControlShutdown(Entity<VgAmControlComponent> ent, ref ComponentShutdown args)
    {
        foreach (var section in ent.Comp.Shielding.ToList())
        {
            if (TryComp<VgAmShieldingComponent>(section, out var shield))
                shield.Control = null;
            QueueDel(section);
        }
        ent.Comp.Shielding.Clear();
        ent.Comp.Cores.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgAmControlComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            Process((uid, comp));
        }
    }

    /// <summary>vg13 process().</summary>
    private void Process(Entity<VgAmControlComponent> ent)
    {
        if (ent.Comp.Exploding)
        {
            _explosion.Explode(_transform.GetMapCoordinates(ent), 8, 10, 12, ent);
            QueueDel(ent);
            return;
        }

        if (!ent.Comp.Active || !_power.IsPowered(ent.Owner))
            return;

        if (Jar(ent) is not { } jarUid || !TryComp<VgAmContainmentComponent>(jarUid, out var jar) || jar.Fuel <= 0)
        {
            TogglePower(ent);
            return;
        }

        CheckCoreStability(ent);
        SetSupply(ent, ent.Comp.StoredPower);

        if (++ent.Comp.PowerCycle >= PowerCycleDelay)
        {
            ProducePower(ent, (jarUid, jar));
            ent.Comp.PowerCycle = 0;
        }
        _nano.Update(ent);
    }

    /// <summary>vg13 produce_power().</summary>
    private void ProducePower(Entity<VgAmControlComponent> ent, Entity<VgAmContainmentComponent> jar)
    {
        _audio.PlayPvs(InjectSound, ent, AudioParams.Default.WithVolume(-6));
        var corePower = ent.Comp.CoreEfficiency;
        if (corePower <= 0)
            return;

        var fuel = UseFuel(jar, ent.Comp.FuelInjection);
        ent.Comp.StoredPower = fuel / corePower * fuel * 20000;

        // vg13: overloading gives the power anyway, and damages the cores.
        if (fuel <= 2 * corePower)
            return;
        var damage = 0;
        if (_random.Prob(0.5f))
            damage = 1;
        if (fuel - corePower > 5)
            damage = 5;
        if (fuel - corePower > 10)
            damage = 20;
        if (damage == 0)
            return;
        foreach (var core in ent.Comp.Cores.ToList())
        {
            if (!TryComp<VgAmShieldingComponent>(core, out var shield))
                continue;
            shield.Stability -= damage;
            if (shield.Stability <= 0)
            {
                ent.Comp.Exploding = true;
                QueueDel(core);
            }
        }
        _audio.PlayPvs(BangSound, ent);
    }

    /// <summary>vg13 check_core_stability(): the cores' average stability, and the control unit's look.</summary>
    private void CheckCoreStability(Entity<VgAmControlComponent> ent)
    {
        var cores = ent.Comp.Cores.Select(c => CompOrNull<VgAmShieldingComponent>(c)?.Stability ?? 0).ToList();
        if (cores.Count == 0)
            return;
        ent.Comp.CoreStability = cores.Average();
        UpdateIcon(ent);
    }

    /// <summary>vg13 update_icon(): control, or control_on / _critical / _fuck by the cores' stability.</summary>
    private void UpdateIcon(Entity<VgAmControlComponent> ent)
    {
        var state = "control";
        if (ent.Comp.Active)
            state = ent.Comp.CoreStability switch { < 25 => "control_fuck", < 50 => "control_critical", _ => "control_on" };
        _appearance.SetData(ent, VgAntimatterVisuals.State, state);
        var jar = Jar(ent) is { } j && TryComp<VgAmContainmentComponent>(j, out var jc) ? "control-" + jc.JarState : "";
        _appearance.SetData(ent, VgAntimatterVisuals.Jar, jar);
    }

    #endregion

    #region Reactor sections

    private Entity<MapGridComponent>? Grid(EntityUid uid)
    {
        return Transform(uid).GridUid is { } grid && TryComp<MapGridComponent>(grid, out var comp) ? (grid, comp) : null;
    }

    private IEnumerable<EntityUid> AnchoredAt(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var e))
            yield return e.Value;
    }

    /// <summary>
    ///     vg13 check_shield_icons() with update_shield_icons = 2, and controllerscan()/assimilate(): the sections that
    ///     join up to the control unit through each other are its; any it had that no longer do melt.
    /// </summary>
    public void Rebuild(Entity<VgAmControlComponent> ent)
    {
        var old = ent.Comp.Shielding.ToHashSet();
        ent.Comp.Shielding.Clear();
        if (Transform(ent).Anchored && Grid(ent) is { } grid)
        {
            var start = _map.LocalToTile(grid, grid, Transform(ent).Coordinates);
            var seen = new HashSet<Vector2i> { start };
            var queue = new Queue<Vector2i>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var tile = queue.Dequeue();
                foreach (var dir in Cardinals)
                {
                    var next = tile + dir.ToIntVec();
                    if (!seen.Add(next))
                        continue;
                    foreach (var e in AnchoredAt(grid, next))
                    {
                        if (!TryComp<VgAmShieldingComponent>(e, out var shield) ||
                            shield.Control != null && shield.Control != ent.Owner)
                        {
                            continue;
                        }
                        shield.Control = ent;
                        ent.Comp.Shielding.Add(e);
                        queue.Enqueue(next);
                    }
                }
            }
        }

        foreach (var lost in old)
        {
            if (ent.Comp.Shielding.Contains(lost) || TerminatingOrDeleted(lost))
                continue;
            if (TryComp<VgAmShieldingComponent>(lost, out var shield))
                shield.Control = null;
            Melt(lost);
        }
        RecalculateCores(ent);
    }

    /// <summary>vg13 core_check(), setup_core() and shutdown_core() for each section, and every section's look.</summary>
    private void RecalculateCores(Entity<VgAmControlComponent> ent)
    {
        ent.Comp.Cores.Clear();
        ent.Comp.CoreEfficiency = 0;
        foreach (var section in ent.Comp.Shielding)
        {
            if (!TryComp<VgAmShieldingComponent>(section, out var shield))
                continue;
            shield.Core = IsCore(section);
            if (shield.Core)
            {
                ent.Comp.Cores.Add(section);
                ent.Comp.CoreEfficiency += shield.Efficiency;
            }
        }
        foreach (var section in ent.Comp.Shielding)
            UpdateShieldingIcon(section);
        CheckCoreStability(ent);
        _nano.Update(ent);
    }

    /// <summary>vg13 core_check(): a section or a control unit on every tile around it.</summary>
    private bool IsCore(EntityUid section)
    {
        if (Grid(section) is not { } grid)
            return false;
        var here = _map.LocalToTile(grid, grid, Transform(section).Coordinates);
        foreach (var dir in AllDirs)
        {
            if (!AnchoredAt(grid, here + dir.ToIntVec())
                    .Any(e => HasComp<VgAmShieldingComponent>(e) || HasComp<VgAmControlComponent>(e)))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>vg13 am_shielding update_icon(): core0/core1 with its glow, or shield_N joined to its neighbours.</summary>
    private void UpdateShieldingIcon(EntityUid section)
    {
        if (!TryComp<VgAmShieldingComponent>(section, out var shield))
            return;
        var active = shield.Control is { } c && CompOrNull<VgAmControlComponent>(c)?.Active == true;
        if (shield.Core)
        {
            _appearance.SetData(section, VgAntimatterVisuals.State, active ? "core1" : "core0");
            _appearance.SetData(section, VgAntimatterVisuals.CoreGlow, active);
            _light.SetEnabled(section, active);
            return;
        }

        _appearance.SetData(section, VgAntimatterVisuals.CoreGlow, false);
        _light.SetEnabled(section, false);
        var dirs = 0;
        if (Grid(section) is { } grid)
        {
            var here = _map.LocalToTile(grid, grid, Transform(section).Coordinates);
            foreach (var (dir, bit) in new[] { (Direction.North, 1), (Direction.South, 2), (Direction.East, 4), (Direction.West, 8) })
            {
                if (AnchoredAt(grid, here + dir.ToIntVec()).Any(e =>
                        TryComp<VgAmShieldingComponent>(e, out var other) && other.Control == shield.Control ||
                        e == shield.Control))
                {
                    dirs |= bit;
                }
            }
        }
        _appearance.SetData(section, VgAntimatterVisuals.State, dirs == 0 ? "shield" : $"shield_{dirs}");
    }

    /// <summary>vg13 am_shielding Destroy(): "melts!".</summary>
    private void Melt(EntityUid section)
    {
        _vgPopup.Visible(section, Loc.GetString("vg-am-shielding-melts", ("target", section)), null, null);
        QueueDel(section);
    }

    /// <summary>vg13 remove_shielding(): the control unit shuts down and looks again.</summary>
    private void OnShieldingShutdown(Entity<VgAmShieldingComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Control is not { } control || !TryComp<VgAmControlComponent>(control, out var comp) ||
            TerminatingOrDeleted(control))
        {
            return;
        }
        ent.Comp.Control = null;
        comp.Shielding.Remove(ent);
        comp.Cores.Remove(ent);
        if (comp.Active)
            TogglePower((control, comp));
        // Not this tick: the section is still on its tile.
        var controlEnt = new Entity<VgAmControlComponent>(control, comp);
        Timer.Spawn(0, () =>
        {
            if (!TerminatingOrDeleted(controlEnt))
                Rebuild(controlEnt);
        });
    }

    /// <summary>vg13 am_shielding attackby() and ex_act(): a blow over 10 knocks half of it off its stability.</summary>
    private void OnShieldingDamaged(Entity<VgAmShieldingComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || !args.DamageIncreased)
            return;
        var hit = delta.GetTotal().Float();
        if (hit <= 10)
            return;
        _audio.PlayPvs(HitSound, ent);
        ent.Comp.Stability -= hit / 2;
        if (ent.Comp.Stability <= 0)
            Melt(ent);
    }

    /// <summary>
    ///     vg13 am_shielding_container attackby(): a multitool deploys the package on the floor beside a linked section
    ///     or a bolted control unit.
    /// </summary>
    private void OnContainerInteractUsing(Entity<VgAmShieldingContainerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.Is(args.Used, Pulsing))
            return;
        var xform = Transform(ent);
        if (_container.IsEntityInContainer(ent) || Grid(ent) is not { } grid)
            return;
        args.Handled = true;
        var user = args.User;
        var tile = _map.LocalToTile(grid, grid, xform.Coordinates);

        if (AnchoredAt(grid, tile).Any(HasComp<VgAmShieldingComponent>))
        {
            _vgPopup.Self(user, Loc.GetString("vg-am-container-occupied"), null);
            return;
        }

        EntityUid? control = null;
        foreach (var dir in Cardinals)
        {
            foreach (var e in AnchoredAt(grid, tile + dir.ToIntVec()))
            {
                if (TryComp<VgAmShieldingComponent>(e, out var shield) && shield.Control != null)
                    control ??= shield.Control;
            }
        }
        if (control == null)
        {
            foreach (var dir in Cardinals)
            {
                foreach (var e in AnchoredAt(grid, tile + dir.ToIntVec()))
                {
                    if (HasComp<VgAmControlComponent>(e) && Transform(e).Anchored)
                        control ??= e;
                }
            }
        }
        if (control is not { } controlUid || !TryComp<VgAmControlComponent>(controlUid, out var controlComp))
        {
            _vgPopup.Self(user, Loc.GetString("vg-am-container-no-control"), null);
            return;
        }

        var section = Spawn(Shielding, _map.GridTileToLocal(grid, grid, tile));
        if (!Transform(section).Anchored)
            _transform.AnchorEntity(section);
        Comp<VgAmShieldingComponent>(section).Control = controlUid;
        controlComp.Shielding.Add(section);
        _audio.PlayPvs(DeploySound, section);
        QueueDel(ent);
        RecalculateCores((controlUid, controlComp));
    }

    #endregion

    #region Fuel jars

    /// <summary>vg13 usefuel(): what it has, up to what's wanted.</summary>
    private float UseFuel(Entity<VgAmContainmentComponent> jar, float wanted)
    {
        wanted = MathF.Min(wanted, jar.Comp.Fuel);
        jar.Comp.Fuel -= wanted;
        UpdateJarIcon(jar);
        return wanted;
    }

    private void UpdateJarIcon(Entity<VgAmContainmentComponent> jar)
    {
        var gauge = jar.Comp.FuelMax <= 0 ? 0 : (int) MathF.Round(jar.Comp.Fuel / jar.Comp.FuelMax * 8);
        _appearance.SetData(jar, VgAntimatterVisuals.Gauge, Math.Clamp(gauge, 0, 8));
    }

    /// <summary>vg13 emitted_harvestable_radiation() for jars: each pulse within range adds pulse / 25 fuel.</summary>
    public void Pulse(MapCoordinates centre, float power, int range)
    {
        var query = EntityQueryEnumerator<VgAmContainmentComponent>();
        while (query.MoveNext(out var uid, out var jar))
        {
            var at = _transform.GetMapCoordinates(uid);
            if (at.MapId != centre.MapId)
                continue;
            var d = at.Position - centre.Position;
            if (MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)) > range + 0.5f)
                continue;
            jar.Fuel = MathF.Min(jar.FuelMax, jar.Fuel + MathF.Round(power / 25));
            UpdateJarIcon((uid, jar));
        }
    }

    #endregion
}
