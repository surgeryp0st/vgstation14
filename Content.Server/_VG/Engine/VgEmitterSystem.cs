// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.Nodes;
using Content.Shared._VG.Body;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.NodeContainer;
using Content.Shared.PDA;
using Content.Shared.Physics;
using Content.Shared.Standing;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's emitter (emitter.dm) and its constant beam (effects/beam.dm). Welded to the floor on a wire and switched
///     on by hand, it draws 300 W from the wire under it; with at least 30% of that it keeps a beam going the way it
///     faces, through windows, grilles and tables, up to 50 tiles or the first dense thing. What the beam ends on gets
///     its 30 burn a second (vg13 apply_beam_damage(): animals half, canisters half, fuel tanks blow), and a field
///     generator takes it as charge (<see cref="VgFieldGeneratorSystem"/>). An ID with access locks the controls
///     while it runs; an emag breaks the lock.
/// </summary>
public sealed class VgEmitterSystem : EntitySystem
{
    [Dependency] private Content.Server._VG.Atmos.VgIdTagMultitoolSystem _idTags = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private NodeGroupSystem _nodes = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgFieldGeneratorSystem _fieldGens = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private const string BeamProto = "VgEmitterBeam";
    private const string SparkProto = "EffectSparks";
    /// <summary>vg13 BEAM_MAX_STEPS.</summary>
    private const int MaxSteps = 50;
    /// <summary>vg13 /obj/effect/beam/emitter base_damage: burn a second at full power.</summary>
    public const float BeamDamage = 30f;
    /// <summary>vg13 machinery process(): every 2 s.</summary>
    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    /// <summary>How often the beam's path is checked (vg13 moves it when anything crosses it).</summary>
    private static readonly TimeSpan LayoutTime = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan DamageTime = TimeSpan.FromSeconds(1);
    private TimeSpan _nextDamage;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgEmitterComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgEmitterComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgEmitterComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<VgEmitterComponent, VgWrenchAttemptEvent>(OnWrenchAttempt);
        SubscribeLocalEvent<VgEmitterComponent, VgWrenchStateChangedEvent>(OnWrenchState);
        SubscribeLocalEvent<VgEmitterComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<VgEmitterComponent, ComponentShutdown>(OnShutdown);
    }

    private int State(EntityUid uid)
    {
        return CompOrNull<VgWrenchableComponent>(uid)?.State ?? 0;
    }

    /// <summary>vg13 get_powernet(): a wire under it to draw from.</summary>
    private bool OnWire(EntityUid uid)
    {
        return TryComp<NodeContainerComponent>(uid, out var nodes) && nodes.Nodes.TryGetValue("input", out var input)
            && input.NodeGroup is { } group && group.Nodes.Count > 1;
    }

    private float Satisfaction(EntityUid uid)
    {
        return TryComp<PowerConsumerComponent>(uid, out var consumer) && consumer.DrawRate > 0
            ? Math.Clamp(consumer.ReceivedPower / consumer.DrawRate, 0f, 1f)
            : 0f;
    }

    /// <summary>vg13 attack_hand().</summary>
    private void OnActivate(Entity<VgEmitterComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        var user = args.User;
        if (State(ent) != 2)
        {
            _vgPopup.Self(user, Loc.GetString("vg-emitter-secure-first", ("target", ent)), null);
            return;
        }

        if (!OnWire(ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-emitter-no-wire", ("target", ent)), null);
            return;
        }

        if (ent.Comp.Locked)
        {
            _vgPopup.Self(user, Loc.GetString("vg-emitter-locked", ("target", ent)), null);
            return;
        }

        if (ent.Comp.Active)
        {
            TurnOff(ent);
            _vgPopup.Visible(user, Loc.GetString("vg-emitter-off", ("user", user), ("target", ent)),
                Loc.GetString("vg-emitter-off-self", ("target", ent)), null);
        }
        else
        {
            TurnOn(ent);
            _vgPopup.Visible(user, Loc.GetString("vg-emitter-on", ("user", user), ("target", ent)),
                Loc.GetString("vg-emitter-on-self", ("target", ent)), null);
        }
    }

    /// <summary>vg13 attackby() with an ID: lock the controls while it runs.</summary>
    private void OnInteractUsing(Entity<VgEmitterComponent> ent, ref InteractUsingEvent args)
    {
        // vg13: a multitool sets the ID tag automation consoles know it by.
        _idTags.TryRetag(ent, ref args);
        if (args.Handled || !(HasComp<IdCardComponent>(args.Used) || HasComp<PdaComponent>(args.Used)))
            return;
        args.Handled = true;
        var user = args.User;
        if (TryComp<Content.Shared.Emag.Components.EmaggedComponent>(ent, out _))
        {
            _vgPopup.Self(user, Loc.GetString("vg-emitter-lock-broken"), null);
            return;
        }

        if (!_access.IsAllowed(user, ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-emitter-access-denied"), null);
            return;
        }

        if (ent.Comp.Active)
        {
            ent.Comp.Locked = !ent.Comp.Locked;
            _vgPopup.Self(user, Loc.GetString(ent.Comp.Locked ? "vg-emitter-now-locked" : "vg-emitter-now-unlocked"), null);
        }
        else
        {
            ent.Comp.Locked = false;
            _vgPopup.Self(user, Loc.GetString("vg-emitter-lock-online", ("target", ent)), null);
        }

        UpdateAppearance(ent);
    }

    /// <summary>vg13 emag_act(): the lock shorts out for good.</summary>
    private void OnEmagged(Entity<VgEmitterComponent> ent, ref GotEmaggedEvent args)
    {
        if (TryComp<Content.Shared.Emag.Components.EmaggedComponent>(ent, out _))
            return;
        ent.Comp.Locked = false;
        _vgPopup.Visible(args.UserUid, Loc.GetString("vg-emitter-emag", ("user", args.UserUid), ("target", ent)),
            Loc.GetString("vg-emitter-emag-self", ("target", ent)), null);
        UpdateAppearance(ent);
        args.Handled = true;
    }

    /// <summary>vg13 wrenchAnchor(): not while it runs.</summary>
    private void OnWrenchAttempt(Entity<VgEmitterComponent> ent, ref VgWrenchAttemptEvent args)
    {
        if (!ent.Comp.Active)
            return;
        args.Cancelled = true;
        args.Reason = Loc.GetString("vg-emitter-turn-off-first", ("target", ent));
    }

    /// <summary>vg13 weldToFloor(): welded down it joins the wire under it, cut loose it leaves it.</summary>
    private void OnWrenchState(Entity<VgEmitterComponent> ent, ref VgWrenchStateChangedEvent args)
    {
        if (TryComp<NodeContainerComponent>(ent, out var nodes) && nodes.Nodes.TryGetValue("input", out var input)
            && input is CableDeviceNode device && device.Enabled != (args.NewState == 2))
        {
            device.Enabled = args.NewState == 2;
            _nodes.QueueReflood(input);
        }

        if (args.NewState != 2 && ent.Comp.Active)
            TurnOff(ent);
        UpdateAppearance(ent);
    }

    private void OnAnchorChanged(Entity<VgEmitterComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && ent.Comp.Active)
            TurnOff(ent);
    }

    private void OnShutdown(Entity<VgEmitterComponent> ent, ref ComponentShutdown args)
    {
        ClearBeam(ent);
    }

    /// <summary>vg13 turn_on(): three quick shots, then one every 2 to 10 s.</summary>
    public void TurnOn(Entity<VgEmitterComponent> ent)
    {
        ent.Comp.Active = true;
        ent.Comp.ShotNumber = 0;
        ent.Comp.NextShot = _timing.CurTime + TimeSpan.FromSeconds(10);
        ent.Comp.NextProcess = _timing.CurTime;
        if (TryComp<PowerConsumerComponent>(ent, out var consumer))
            consumer.DrawRate = ent.Comp.ActiveLoad;
        UpdateAppearance(ent);
    }

    public void TurnOff(Entity<VgEmitterComponent> ent)
    {
        ent.Comp.Active = false;
        ent.Comp.Powered = false;
        if (TryComp<PowerConsumerComponent>(ent, out var consumer))
            consumer.DrawRate = 0f;
        ClearBeam(ent);
        UpdateAppearance(ent);
    }

    private void UpdateAppearance(Entity<VgEmitterComponent> ent)
    {
        _appearance.SetData(ent, VgEmitterVisuals.State, State(ent));
        _appearance.SetData(ent, VgEmitterVisuals.Firing, ent.Comp.Active && ent.Comp.Powered);
        _appearance.SetData(ent, VgEmitterVisuals.Locked, ent.Comp.Locked);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var damage = now >= _nextDamage;
        if (damage)
            _nextDamage = now + DamageTime;

        var query = EntityQueryEnumerator<VgEmitterComponent>();
        while (query.MoveNext(out var uid, out var emitter))
        {
            if (!emitter.Active)
                continue;
            var ent = (uid, emitter);
            if (now >= emitter.NextProcess)
            {
                emitter.NextProcess = now + ProcessTime;
                Process(ent);
            }

            if (!emitter.Powered)
                continue;
            if (now >= emitter.NextLayout)
            {
                emitter.NextLayout = now + LayoutTime;
                Layout(ent);
            }

            if (damage && emitter.Target is { } target)
                Burn(uid, target, emitter.Power * BeamDamage * (float) DamageTime.TotalSeconds);
        }
    }

    /// <summary>vg13 <c>for(var/obj/effect/beam/emitter/B in beams) B.get_damage()</c>: the damage of the beams ending on it.</summary>
    public float BeamDamageOn(EntityUid target)
    {
        var total = 0f;
        var query = EntityQueryEnumerator<VgEmitterComponent>();
        while (query.MoveNext(out var emitter))
        {
            if (emitter.Active && emitter.Powered && emitter.Target == target)
                total += emitter.Power * BeamDamage;
        }
        return total;
    }

    /// <summary>vg13 process(): power, and the sparks of its shots.</summary>
    private void Process(Entity<VgEmitterComponent> ent)
    {
        var (uid, comp) = ent;
        if (!Transform(uid).Anchored || State(uid) != 2 || !OnWire(uid))
        {
            TurnOff(ent);
            return;
        }

        var satisfaction = Satisfaction(uid);
        if (satisfaction <= comp.MinSatisfaction)
        {
            if (comp.Powered)
            {
                comp.Powered = false;
                ClearBeam(ent);
                UpdateAppearance(ent);
            }

            return;
        }

        comp.Power = comp.BeamPower * satisfaction;
        if (!comp.Powered)
        {
            comp.Powered = true;
            comp.NextLayout = _timing.CurTime;
            UpdateAppearance(ent);
        }

        if (_timing.CurTime < comp.NextShot)
            return;
        if (comp.ShotNumber < 3)
        {
            comp.ShotNumber++;
            comp.NextShot = _timing.CurTime + TimeSpan.FromSeconds(0.2);
        }
        else
        {
            comp.ShotNumber = 0;
            comp.NextShot = _timing.CurTime + TimeSpan.FromSeconds(_random.Next(20, 101) / 10.0);
        }

        if (_random.Prob(0.35f))
            Spawn(SparkProto, Transform(uid).Coordinates);
    }

    private void ClearBeam(Entity<VgEmitterComponent> ent)
    {
        foreach (var beam in ent.Comp.Beam)
        {
            QueueDel(beam);
        }

        ent.Comp.Beam.Clear();
        SetTarget(ent, null);
    }

    /// <summary>vg13 connect_to() and disconnect(): what the beam ends on hears of it.</summary>
    private void SetTarget(Entity<VgEmitterComponent> ent, EntityUid? target)
    {
        var old = ent.Comp.Target;
        if (old == target)
            return;
        ent.Comp.Target = target;
        if (old is { } before && !TerminatingOrDeleted(before))
        {
            _fieldGens.BeamDisconnect(before, ent);
            Touch(before, ent.Comp.Power);
        }

        if (target is { } after)
        {
            _fieldGens.BeamConnect(after, ent);
            Touch(after, ent.Comp.Power);
        }
    }

    /// <summary>vg13 beam_connect()/beam_disconnect() damage: exosuits take a hit, fuel tanks blow.</summary>
    private void Touch(EntityUid target, float power)
    {
        if (HasComp<ReagentTankComponent>(target) && power * BeamDamage >= 15)
            Hurt(target, 1000);
        else if (HasComp<Content.Shared.Mech.Components.MechComponent>(target))
            Hurt(target, power * BeamDamage);
    }

    /// <summary>vg13 handle_beams(): damage for the time the beam was on it.</summary>
    private void Burn(EntityUid emitter, EntityUid target, float damage)
    {
        if (TerminatingOrDeleted(target))
            return;
        if (HasComp<MobStateComponent>(target))
            Hurt(target, HasComp<VgBodyComponent>(target) ? damage : damage / 2, emitter);
        else if (HasComp<GasCanisterComponent>(target))
            Hurt(target, damage / 2, emitter);
    }

    private void Hurt(EntityUid target, float amount, EntityUid? origin = null)
    {
        var spec = new DamageSpecifier();
        spec.DamageDict["Burn"] = amount;
        _damageable.TryChangeDamage(target, spec, origin: origin);
    }

    /// <summary>
    ///     vg13 /obj/effect/beam emit(): from the emitter's tile the way it faces, a beam tile at a time, through what
    ///     lets light by (windows, grilles, tables, open doors, people lying down), until something dense stops it.
    /// </summary>
    private void Layout(Entity<VgEmitterComponent> ent)
    {
        var (uid, comp) = ent;
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            ClearBeam(ent);
            return;
        }

        var dir = xform.LocalRotation.GetCardinalDir();
        var step = dir.ToIntVec();
        var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var path = new List<Vector2i>();
        EntityUid? target = null;
        for (var i = 0; i < MaxSteps; i++)
        {
            tile += step;
            if (Blocker(uid, gridUid, grid, tile) is { } hit)
            {
                target = hit;
                break;
            }

            path.Add(tile);
        }

        if (!SamePath(comp, gridUid, grid, path))
        {
            foreach (var beam in comp.Beam)
            {
                QueueDel(beam);
            }

            comp.Beam.Clear();
            var rotation = dir.ToAngle();
            foreach (var t in path)
            {
                var beam = Spawn(BeamProto, _map.GridTileToLocal(gridUid, grid, t));
                _transform.SetLocalRotation(beam, rotation);
                comp.Beam.Add(beam);
            }
        }

        SetTarget(ent, target);
    }

    private bool SamePath(VgEmitterComponent comp, EntityUid gridUid, MapGridComponent grid, List<Vector2i> path)
    {
        if (path.Count != comp.Beam.Count)
            return false;
        for (var i = 0; i < path.Count; i++)
        {
            var beam = comp.Beam[i];
            if (TerminatingOrDeleted(beam))
                return false;
            var bx = Transform(beam);
            if (bx.GridUid != gridUid || _map.TileIndicesFor(gridUid, grid, bx.Coordinates) != path[i])
                return false;
        }

        return true;
    }

    /// <summary>
    ///     The first dense thing on the tile that light doesn't pass (vg13 pass_flags PASSTABLE | PASSGLASS |
    ///     PASSGRILLE | PASSRAILING): walls, machines, closed doors, standing mobs. Windows and glass doors aren't opaque.
    /// </summary>
    private EntityUid? Blocker(EntityUid emitter, EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var other))
        {
            if (Stops(emitter, other.Value))
                return other;
        }

        foreach (var other in _lookup.GetLocalEntitiesIntersecting(gridUid, tile, -0.05f, LookupFlags.Dynamic, grid))
        {
            if (Stops(emitter, other))
                return other;
        }

        return null;
    }

    private bool Stops(EntityUid emitter, EntityUid other)
    {
        if (other == emitter || HasComp<VgEmitterBeamComponent>(other))
            return false;
        if (!TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide || !body.Hard)
            return false;
        if ((body.CollisionLayer & (int) CollisionGroup.Opaque) == 0)
            return false;
        return !(HasComp<MobStateComponent>(other) && _standing.IsDown(other));
    }
}
