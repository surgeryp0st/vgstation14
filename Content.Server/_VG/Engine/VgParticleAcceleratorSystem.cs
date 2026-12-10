// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Content.Server._VG.Power;
using Content.Server._VG.Tools;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Radiation;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's particle accelerator (particle_accelerator/*.dm). Seven parts, each bolted down with a wrench, wired with
///     a length of cable and closed with a screwdriver (every step undone with the tool before it): the end cap, fuel
///     chamber, power box and centre emitter in a line the way the accelerator faces, the left and right emitters
///     either side of the centre one, and the control box beside the fuel chamber. A scan from the control box joins
///     the parts facing its way; switched on (10 kW from the area, 500 W idle), every 2 s the centre emitter fires a
///     three-tile-wide particle at most every 5 s, of the strength set on the control box (0 to 2), which flies 12 to
///     20 tiles irradiating whoever it passes, charging the singularity generator it hits, and feeding the
///     singularity that eats it. It shuts down if a part goes.
/// </summary>
public sealed class VgParticleAcceleratorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VgCableCoilSystem _cables = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgSingularitySystem _singularity = default!;
    [Dependency] private VgTileMovementSystem _tileMovement = default!;
    [Dependency] private VgToolUseSystem _tool = default!;

    private const string Cable = "Cable";
    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>vg13 particle_emitter fire_delay.</summary>
    private static readonly TimeSpan FireDelay = TimeSpan.FromSeconds(5);
    /// <summary>vg13 move(1): a tile a tick.</summary>
    private static readonly TimeSpan ParticleStep = TimeSpan.FromSeconds(0.1);
    private const float IdleLoad = 500;
    private const float ActiveLoad = 10000;

    /// <summary>vg13 emit_particle(): the particle for each strength.</summary>
    private static readonly string[] Particles =
    {
        "VgAcceleratedParticleWeak", "VgAcceleratedParticle", "VgAcceleratedParticleStrong", "VgAcceleratedParticlePowerful",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgParticleAcceleratorPartComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgParticleAcceleratorPartComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgParticleAcceleratorPartComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgParticleAcceleratorPartComponent, ComponentShutdown>(OnPartShutdown);
        SubscribeLocalEvent<VgParticleAcceleratorControlComponent, ActivateInWorldEvent>(OnInteractHand);
        SubscribeLocalEvent<VgParticleAcceleratorControlComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<VgParticleAcceleratorControlComponent, VgParticleAcceleratorMessage>(OnMessage);
        SubscribeLocalEvent<VgParticleAcceleratorControlComponent, ComponentShutdown>(OnControlShutdown);
        SubscribeLocalEvent<VgAcceleratedParticleComponent, MapInitEvent>(OnParticleMapInit);
    }

    private void OnMapInit(Entity<VgParticleAcceleratorPartComponent> ent, ref MapInitEvent args)
    {
        // A part the map leaves bolted down stays so.
        if (ent.Comp.Construction > 0 && !Transform(ent).Anchored)
            _transform.AnchorEntity(ent);
        if (TryComp<VgParticleAcceleratorControlComponent>(ent, out var control))
            control.NextProcess = _timing.CurTime + ProcessTime;
        UpdatePower(ent.Owner);
        UpdateIcon(ent.Owner);
    }

    private void OnParticleMapInit(Entity<VgAcceleratedParticleComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextMove = _timing.CurTime + ParticleStep;
    }

    #region Building

    /// <summary>vg13 process_tool_hit().</summary>
    private void OnInteractUsing(Entity<VgParticleAcceleratorPartComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        var used = args.Used;
        var state = ent.Comp.Construction;
        string? say = null;
        var next = state;

        switch (state)
        {
            case 0 when _tool.Is(used, VgToolUseSystem.Wrench):
                if (!_transform.AnchorEntity(ent))
                    return;
                _tool.Sound(used, user);
                say = "vg-pa-bolt";
                next = 1;
                break;
            case 1 when _tool.Is(used, VgToolUseSystem.Wrench):
                _transform.Unanchor(ent);
                _tool.Sound(used, user);
                say = "vg-pa-unbolt";
                next = 0;
                break;
            case 1 when CompOrNull<StackComponent>(used)?.StackTypeId.Id == Cable:
                if (!_stacks.TryUse((used, Comp<StackComponent>(used)), 1))
                    return;
                _tool.Sound(new Robust.Shared.Audio.SoundPathSpecifier("/Audio/_VG/Items/zip.ogg"), ent);
                say = "vg-pa-wire";
                next = 2;
                break;
            case 2 when _tool.Is(used, VgToolUseSystem.Wirecutter):
                _tool.Sound(used, user);
                _cables.SpawnCoil(Transform(user).Coordinates, 1, Color.Red);
                say = "vg-pa-unwire";
                next = 1;
                break;
            case 2 when _tool.Is(used, VgToolUseSystem.Screwdriver):
                _tool.Sound(used, user);
                say = "vg-pa-close";
                next = 3;
                break;
            case 3 when _tool.Is(used, VgToolUseSystem.Screwdriver):
                _tool.Sound(used, user);
                say = "vg-pa-open";
                next = 2;
                break;
        }

        if (say == null)
            return;

        args.Handled = true;
        _tool.Say(user, ent, say);
        ent.Comp.Construction = next;

        if (TryComp<VgParticleAcceleratorControlComponent>(ent, out var control))
        {
            if (next < 3)
            {
                control.Active = false;
                UpdateState((ent, control));
            }
            UpdatePower(ent.Owner);
        }
        else if (next < 3 && ent.Comp.Master is { } master &&
                 TryComp<VgParticleAcceleratorControlComponent>(master, out var masterControl))
        {
            UpdateState((master, masterControl));
        }

        UpdateIcon(ent.Owner);
    }

    /// <summary>vg13 examine(): how far built it is, or what it does once it runs.</summary>
    private void OnExamined(Entity<VgParticleAcceleratorPartComponent> ent, ref ExaminedEvent args)
    {
        var id = ent.Comp.Construction switch
        {
            0 => "vg-pa-examine-0",
            1 => "vg-pa-examine-1",
            2 => "vg-pa-examine-2",
            _ when ent.Comp.Powered || CompOrNull<VgParticleAcceleratorControlComponent>(ent)?.Active == true =>
                $"vg-pa-desc-{ent.Comp.Part}",
            _ => "vg-pa-examine-3",
        };
        args.PushMarkup(Loc.GetString(id, ("part", ent.Owner)));
    }

    /// <summary>vg13 part Destroy(): the control box looks again.</summary>
    private void OnPartShutdown(Entity<VgParticleAcceleratorPartComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Master is { } master && master != ent.Owner &&
            TryComp<VgParticleAcceleratorControlComponent>(master, out var control) && !TerminatingOrDeleted(master))
            UpdateState((master, control));
    }

    private void OnControlShutdown(Entity<VgParticleAcceleratorControlComponent> ent, ref ComponentShutdown args)
    {
        foreach (var part in ent.Comp.Connected)
        {
            if (TryComp<VgParticleAcceleratorPartComponent>(part, out var comp) && comp.Master == ent.Owner)
            {
                comp.Master = null;
                comp.Powered = false;
                comp.Strength = null;
                if (!TerminatingOrDeleted(part))
                    UpdateIcon(part);
            }
        }
    }

    #endregion

    #region Control box

    /// <summary>vg13 control_box attack_hand(): the console once it's assembled (vg13's wire window at stage 2 is not ported).</summary>
    private void OnInteractHand(Entity<VgParticleAcceleratorControlComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !TryComp<VgParticleAcceleratorPartComponent>(ent, out var part) || part.Construction < 3)
            return;
        args.Handled = true;
        if (!_power.IsPowered(ent))
            return;
        _ui.OpenUi(ent.Owner, VgParticleAcceleratorUiKey.Key, args.User);
        UpdateUi(ent);
    }

    /// <summary>vg13 Topic().</summary>
    private void OnMessage(Entity<VgParticleAcceleratorControlComponent> ent, ref VgParticleAcceleratorMessage args)
    {
        if (!_power.IsPowered(ent))
            return;

        switch (args.Action)
        {
            case VgParticleAcceleratorAction.Scan:
                Scan(ent);
                break;
            case VgParticleAcceleratorAction.TogglePower:
                if (ent.Comp.Assembled)
                    TogglePower(ent, args.Actor);
                break;
            case VgParticleAcceleratorAction.StrengthUp:
                if (ent.Comp.Assembled)
                {
                    var old = ent.Comp.Strength;
                    ent.Comp.Strength = Math.Min(ent.Comp.Strength + 1, ent.Comp.StrengthLimit);
                    if (ent.Comp.Strength != old)
                        Log.Info($"{ToPrettyString(args.Actor)} set {ToPrettyString(ent)} to strength {ent.Comp.Strength}.");
                    StrengthChange(ent);
                }
                break;
            case VgParticleAcceleratorAction.StrengthDown:
                if (ent.Comp.Assembled)
                {
                    ent.Comp.Strength = Math.Max(ent.Comp.Strength - 1, 0);
                    StrengthChange(ent);
                }
                break;
        }

        UpdateIcon(ent.Owner);
        UpdateUi(ent);
    }

    /// <summary>vg13 power_change(): without power it stops, and the parts go dark.</summary>
    private void OnPowerChanged(Entity<VgParticleAcceleratorControlComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            ent.Comp.Active = false;
        foreach (var part in ent.Comp.Connected)
            SetPartPower(part, false, null);
        UpdatePower(ent.Owner);
        UpdateIcon(ent.Owner);
        UpdateUi(ent);
    }

    /// <summary>vg13 update_state(): taken apart, it forgets its parts; assembled, it scans for them.</summary>
    private void UpdateState(Entity<VgParticleAcceleratorControlComponent> ent)
    {
        var part = Comp<VgParticleAcceleratorPartComponent>(ent);
        if (part.Construction < 3)
        {
            ent.Comp.Assembled = false;
            ent.Comp.Active = false;
            foreach (var connected in ent.Comp.Connected)
                SetPartPower(connected, false, null);
            ent.Comp.Connected.Clear();
        }
        else if (!Scan(ent))
        {
            ent.Comp.Active = false;
            ent.Comp.Connected.Clear();
        }

        UpdatePower(ent.Owner);
        UpdateIcon(ent.Owner);
        UpdateUi(ent);
    }

    /// <summary>
    ///     vg13 part_scan(): it turns to face the way of the fuel chamber beside it, then looks for each part where it
    ///     belongs, facing that way and assembled.
    /// </summary>
    public bool Scan(Entity<VgParticleAcceleratorControlComponent> ent)
    {
        ent.Comp.Connected.Clear();
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            ent.Comp.Assembled = false;
            return false;
        }

        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (x == 0 && y == 0)
                continue;
            if (PartAt((gridUid, grid), here + new Vector2i(x, y)) is { } chamber &&
                chamber.Comp.Part == VgParticleAcceleratorPart.FuelChamber)
                _transform.SetLocalRotation(ent, Transform(chamber).LocalRotation, xform);
        }

        var dir = xform.LocalRotation.GetCardinalDir();
        var d = dir.ToIntVec();
        var right = new Vector2i(-d.Y, d.X);
        var left = -right;
        var tally = 0;

        var t = here + right;
        tally += Check(ent, (gridUid, grid), t, VgParticleAcceleratorPart.FuelChamber, dir);
        t -= d;
        tally += Check(ent, (gridUid, grid), t, VgParticleAcceleratorPart.EndCap, dir);
        t += d * 2;
        tally += Check(ent, (gridUid, grid), t, VgParticleAcceleratorPart.PowerBox, dir);
        t += d;
        tally += Check(ent, (gridUid, grid), t, VgParticleAcceleratorPart.EmitterCenter, dir);
        tally += Check(ent, (gridUid, grid), t + left, VgParticleAcceleratorPart.EmitterLeft, dir);
        tally += Check(ent, (gridUid, grid), t + right, VgParticleAcceleratorPart.EmitterRight, dir);

        ent.Comp.Assembled = tally >= 6;
        return ent.Comp.Assembled;
    }

    private Entity<VgParticleAcceleratorPartComponent>? PartAt(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, grid, tile);
        while (anchored.MoveNext(out var e))
        {
            if (TryComp<VgParticleAcceleratorPartComponent>(e.Value, out var part))
                return (e.Value, part);
        }
        return null;
    }

    /// <summary>vg13 check_part(), connect_master() and report_ready().</summary>
    private int Check(Entity<VgParticleAcceleratorControlComponent> ent, Entity<MapGridComponent> grid, Vector2i tile,
        VgParticleAcceleratorPart kind, Direction dir)
    {
        if (PartAt(grid, tile) is not { } part || part.Comp.Part != kind)
            return 0;
        if (Transform(part).LocalRotation.GetCardinalDir() != dir)
            return 0;
        part.Comp.Master = ent;
        if (part.Comp.Construction < 3)
            return 0;
        ent.Comp.Connected.Add(part);
        return 1;
    }

    /// <summary>vg13 toggle_power().</summary>
    private void TogglePower(Entity<VgParticleAcceleratorControlComponent> ent, EntityUid? user)
    {
        ent.Comp.Active = !ent.Comp.Active;
        Log.Info($"{ToPrettyString(ent)} turned {(ent.Comp.Active ? "on" : "off")} by {ToPrettyString(user)}.");
        foreach (var part in ent.Comp.Connected)
            SetPartPower(part, ent.Comp.Active, ent.Comp.Active ? ent.Comp.Strength : null);
        UpdatePower(ent.Owner);
        UpdateIcon(ent.Owner);
    }

    /// <summary>vg13 strength_change().</summary>
    private void StrengthChange(Entity<VgParticleAcceleratorControlComponent> ent)
    {
        foreach (var part in ent.Comp.Connected)
        {
            if (TryComp<VgParticleAcceleratorPartComponent>(part, out var comp))
            {
                comp.Strength = ent.Comp.Strength;
                UpdateIcon(part);
            }
        }
    }

    private void SetPartPower(EntityUid uid, bool powered, int? strength)
    {
        if (!TryComp<VgParticleAcceleratorPartComponent>(uid, out var part))
            return;
        part.Powered = powered;
        part.Strength = strength;
        UpdateIcon(uid);
    }

    /// <summary>vg13 use_power: none until assembled, 500 W idle, 10 kW running.</summary>
    private void UpdatePower(EntityUid uid)
    {
        if (!TryComp<VgParticleAcceleratorControlComponent>(uid, out var control) ||
            !TryComp<VgParticleAcceleratorPartComponent>(uid, out var part))
            return;
        if (!TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
        {
            Log.Error($"{ToPrettyString(uid)}: a particle accelerator control box with no power receiver.");
            return;
        }
        var load = part.Construction < 3 ? 0 : control.Active ? ActiveLoad : IdleLoad;
        _power.SetLoad((uid, receiver), load);
    }

    private void UpdateUi(Entity<VgParticleAcceleratorControlComponent> ent)
    {
        _ui.SetUiState(ent.Owner, VgParticleAcceleratorUiKey.Key,
            new VgParticleAcceleratorState(ent.Comp.Assembled, ent.Comp.Active, ent.Comp.Strength));
    }

    /// <summary>vg13 update_icon() for a part and for the control box.</summary>
    private void UpdateIcon(EntityUid uid)
    {
        if (!TryComp<VgParticleAcceleratorPartComponent>(uid, out var comp))
            return;
        var ent = (Entity<VgParticleAcceleratorPartComponent>) (uid, comp);

        var reference = ent.Comp.Reference;
        string state;
        var light = false;
        if (TryComp<VgParticleAcceleratorControlComponent>(ent, out var control))
        {
            var powered = _power.IsPowered(ent.Owner);
            if (control.Active)
            {
                state = $"{reference}p{control.Strength}";
                light = true;
            }
            else if (ent.Comp.Construction >= 3 && !powered)
            {
                state = $"{reference}w";
            }
            else if (ent.Comp.Construction >= 3)
            {
                state = control.Assembled ? $"{reference}p" : $"{reference}c";
                light = true;
            }
            else
            {
                state = ent.Comp.Construction == 2 ? $"{reference}w" : reference;
            }
        }
        else
        {
            state = ent.Comp.Construction switch
            {
                < 2 => reference,
                2 => $"{reference}w",
                _ when ent.Comp.Powered => $"{reference}p{ent.Comp.Strength}",
                _ => $"{reference}c",
            };
        }

        _appearance.SetData(ent, VgParticleAcceleratorVisuals.State, state);
        _appearance.SetData(ent, VgParticleAcceleratorVisuals.Light, light);
    }

    #endregion

    #region Particles

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var controls = EntityQueryEnumerator<VgParticleAcceleratorControlComponent>();
        while (controls.MoveNext(out var uid, out var control))
        {
            if (now < control.NextProcess)
                continue;
            control.NextProcess = now + ProcessTime;
            Process((uid, control), now);
        }

        var particles = EntityQueryEnumerator<VgAcceleratedParticleComponent>();
        while (particles.MoveNext(out var uid, out var particle))
        {
            if (now < particle.NextMove)
                continue;
            particle.NextMove = now + ParticleStep;
            MoveParticle((uid, particle));
        }
    }

    /// <summary>vg13 control_box process(): a part gone shuts it down; otherwise the centre emitter fires.</summary>
    private void Process(Entity<VgParticleAcceleratorControlComponent> ent, TimeSpan now)
    {
        if (!ent.Comp.Active)
            return;

        ent.Comp.Connected.RemoveAll(p => TerminatingOrDeleted(p) ||
                                          CompOrNull<VgParticleAcceleratorPartComponent>(p)?.Construction < 3);
        if (ent.Comp.Connected.Count < 6)
        {
            Log.Info($"{ToPrettyString(ent)} lost a connected part and powered down.");
            TogglePower(ent, null);
            UpdateUi(ent);
            return;
        }

        foreach (var uid in ent.Comp.Connected)
        {
            if (TryComp<VgParticleAcceleratorPartComponent>(uid, out var part) &&
                part.Part == VgParticleAcceleratorPart.EmitterCenter)
                Emit((uid, part), ent.Comp.Strength, now);
        }
    }

    /// <summary>vg13 emit_particle(): a particle the way the emitter faces, at most every 5 s.</summary>
    private void Emit(Entity<VgParticleAcceleratorPartComponent> emitter, int strength, TimeSpan now)
    {
        if (now < emitter.Comp.NextShot || strength < 0 || strength >= Particles.Length)
            return;
        emitter.Comp.NextShot = now + FireDelay;

        var xform = Transform(emitter);
        var particle = Spawn(Particles[strength], xform.Coordinates);
        var comp = Comp<VgAcceleratedParticleComponent>(particle);
        comp.Dir = xform.LocalRotation.GetCardinalDir();
        _transform.SetLocalRotation(particle, xform.LocalRotation);
    }

    /// <summary>
    ///     vg13 accelerated_particle move() and to_bump(): a tile on, through anything; what's in its three tiles is
    ///     irradiated (energy × 3) or charged once, and a singularity there eats it.
    /// </summary>
    private void MoveParticle(Entity<VgAcceleratedParticleComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            QueueDel(ent);
            return;
        }

        var d = ent.Comp.Dir.ToIntVec();
        var tile = _map.LocalToTile(gridUid, grid, xform.Coordinates) + d;
        var target = _map.TileCenterToVector((gridUid, grid), tile);
        _tileMovement.Slide(ent, new EntityCoordinates(gridUid, target), ParticleStep);

        var side = new Vector2i(-d.Y, d.X);
        foreach (var t in new[] { tile, tile + side, tile - side })
        {
            foreach (var other in _lookup.GetLocalEntitiesIntersecting(gridUid, t, -0.05f, LookupFlags.Dynamic | LookupFlags.Static, grid))
            {
                if (other == ent.Owner || TerminatingOrDeleted(ent))
                    continue;

                if (TryComp<VgSingularityComponent>(other, out var sing))
                {
                    _singularity.Consume((other, sing), ent);
                    return;
                }

                if (!ent.Comp.Hit.Add(other))
                    continue;

                if (HasComp<VgRadiationComponent>(other))
                    _radiation.Irradiate(other, ent.Comp.Energy * 3);
                else if (TryComp<VgSingularityGeneratorComponent>(other, out var gen))
                    gen.Energy += ent.Comp.Energy;
            }
        }

        if (--ent.Comp.Range <= 0)
            QueueDel(ent);
    }

    #endregion
}
