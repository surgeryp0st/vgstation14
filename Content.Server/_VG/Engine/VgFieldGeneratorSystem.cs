// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Machines;
using Content.Server.Electrocution;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Laws.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's field generators and containment fields (field_generator.dm, containment_field.dm). Emitter beams charge
///     a generator (30 a beam every 2 s, up to 250); switched on by hand once welded down, it warms up for 10 s, then
///     throws fields to each switched-on generator in a straight line up to 8 tiles away, through nothing dense. Each
///     2 s it pays one for itself and half one per field out of its charge, borrowing from the generators it's joined
///     to; when none of them can pay, it shuts down and its fields go. A field shocks whoever touches it, and half
///     the time whoever comes up next to it, and throws them clear.
/// </summary>
public sealed class VgFieldGeneratorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgTileMovementSystem _tileMovement = default!;
    [Dependency] private VgWrenchableSystem _wrench = default!;

    private const string FieldProto = "VgContainmentField";
    /// <summary>vg13 field_generator_max_power.</summary>
    public const float MaxPower = 250f;
    private const int PowerLevels = 6;
    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WarmTime = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShockCooldown = TimeSpan.FromSeconds(2);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgFieldGeneratorComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<VgFieldGeneratorComponent, VgWrenchAttemptEvent>(OnWrenchAttempt);
        SubscribeLocalEvent<VgFieldGeneratorComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VgFieldGeneratorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgContainmentFieldComponent, ComponentShutdown>(OnFieldShutdown);
        SubscribeLocalEvent<VgContainmentFieldComponent, ActivateInWorldEvent>(OnFieldTouched);
        SubscribeLocalEvent<VgContainmentFieldComponent, StartCollideEvent>(OnFieldNear);
    }

    private void OnMapInit(Entity<VgFieldGeneratorComponent> ent, ref MapInitEvent args)
    {
        UpdateAppearance(ent);
    }

    /// <summary>vg13 attack_hand(): switched on, it can't be switched off.</summary>
    private void OnActivate(Entity<VgFieldGeneratorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        var user = args.User;
        if (!_wrench.Welded(ent))
        {
            _vgPopup.Self(user, Loc.GetString("vg-field-gen-secure-first", ("target", ent)), null);
            return;
        }

        if (ent.Comp.Active >= 1)
        {
            _vgPopup.Self(user, Loc.GetString("vg-field-gen-cant-off", ("target", ent)), null);
            return;
        }

        _vgPopup.Visible(user, Loc.GetString("vg-field-gen-on", ("user", user), ("target", ent)),
            Loc.GetString("vg-field-gen-on-self", ("target", ent)), null);
        TurnOn(ent);
    }

    private void OnWrenchAttempt(Entity<VgFieldGeneratorComponent> ent, ref VgWrenchAttemptEvent args)
    {
        if (ent.Comp.Active == 0)
            return;
        args.Cancelled = true;
        args.Reason = Loc.GetString("vg-field-gen-turn-off-first", ("target", ent));
    }

    private void OnShutdown(Entity<VgFieldGeneratorComponent> ent, ref ComponentShutdown args)
    {
        Cleanup(ent);
    }

    /// <summary>vg13 turn_on(): a warm-up step every 5 s, the fields at the third.</summary>
    public void TurnOn(Entity<VgFieldGeneratorComponent> ent)
    {
        ent.Comp.Active = 1;
        ent.Comp.WarmingUp = 1;
        ent.Comp.NextWarm = _timing.CurTime + WarmTime;
        UpdateAppearance(ent);
    }

    public void TurnOff(Entity<VgFieldGeneratorComponent> ent)
    {
        ent.Comp.Active = 0;
        ent.Comp.WarmingUp = 0;
        Cleanup(ent);
        UpdateAppearance(ent);
    }

    public void BeamConnect(EntityUid target, EntityUid emitter)
    {
        if (TryComp<VgFieldGeneratorComponent>(target, out var gen))
            gen.Beams.Add(emitter);
    }

    public void BeamDisconnect(EntityUid target, EntityUid emitter)
    {
        if (TryComp<VgFieldGeneratorComponent>(target, out var gen))
            gen.Beams.Remove(emitter);
    }

    private void UpdateAppearance(Entity<VgFieldGeneratorComponent> ent)
    {
        var level = Math.Clamp((int) MathF.Round(PowerLevels * ent.Comp.Power / MaxPower, MidpointRounding.AwayFromZero), 0, PowerLevels);
        _appearance.SetData(ent, VgFieldGeneratorVisuals.Warming, ent.Comp.Active == 1 ? ent.Comp.WarmingUp : 0);
        _appearance.SetData(ent, VgFieldGeneratorVisuals.On, ent.Comp.Fields.Count > 0);
        _appearance.SetData(ent, VgFieldGeneratorVisuals.Charge, level);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgFieldGeneratorComponent>();
        while (query.MoveNext(out var uid, out var gen))
        {
            if (gen.Active == 1 && now >= gen.NextWarm)
            {
                gen.WarmingUp++;
                gen.NextWarm = now + WarmTime;
                if (gen.WarmingUp >= 3)
                    StartFields((uid, gen));
                UpdateAppearance((uid, gen));
            }

            if (now < gen.NextProcess)
                continue;
            gen.NextProcess = now + ProcessTime;
            Process((uid, gen));
        }
    }

    /// <summary>vg13 process(): the beams on it charge it; running (or charged) it pays for its fields.</summary>
    private void Process(Entity<VgFieldGeneratorComponent> ent)
    {
        var gen = ent.Comp;
        var hit = false;
        foreach (var emitter in gen.Beams)
        {
            if (TryComp<VgEmitterComponent>(emitter, out var em) && em.Active && em.Powered && em.Target == ent.Owner)
            {
                gen.Power += em.Power * VgEmitterSystem.BeamDamage;
                hit = true;
            }
        }

        if (gen.Active == 2 || hit)
        {
            CalcPower(ent);
            UpdateAppearance(ent);
        }
    }

    /// <summary>vg13 calc_power(): one, plus half one a field, rounded.</summary>
    private void CalcPower(Entity<VgFieldGeneratorComponent> ent)
    {
        var gen = ent.Comp;
        if (gen.Power > MaxPower)
            gen.Power = MaxPower;
        var draw = (int) Math.Round((2 + gen.Fields.Count) / 2.0, MidpointRounding.AwayFromZero);
        if (DrawPower(ent, draw, 0, null, null))
            return;
        _vgPopup.Visible(ent, Loc.GetString("vg-field-gen-shuts-down", ("target", ent)), null, null);
        TurnOff(ent);
        gen.Power = 0;
    }

    /// <summary>vg13 draw_power(): from its own charge, then from the generators it's joined to, eight deep at most.</summary>
    private bool DrawPower(Entity<VgFieldGeneratorComponent> ent, float draw, int failsafe, EntityUid? asker, EntityUid? last)
    {
        if (asker == ent.Owner || failsafe >= 8)
            return false;
        failsafe++;
        var gen = ent.Comp;
        if (gen.Power >= draw)
        {
            gen.Power -= draw;
            return true;
        }

        draw -= gen.Power;
        gen.Power = 0;
        foreach (var other in gen.Connected)
        {
            if (other == last || !TryComp<VgFieldGeneratorComponent>(other, out var otherGen))
                continue;
            return asker != null
                ? DrawPower((other, otherGen), draw, failsafe, asker, ent)
                : DrawPower((other, otherGen), draw, failsafe, ent, ent);
        }

        return false;
    }

    /// <summary>vg13 start_fields(): fields each way.</summary>
    private void StartFields(Entity<VgFieldGeneratorComponent> ent)
    {
        var xform = Transform(ent);
        if (!_wrench.Welded(ent) || !xform.Anchored)
        {
            TurnOff(ent);
            return;
        }

        ent.Comp.Active = 2;
        foreach (var dir in new[] { Direction.North, Direction.South, Direction.East, Direction.West })
        {
            SetupField(ent, dir);
        }

        UpdateAppearance(ent);
    }

    /// <summary>
    ///     vg13 setup_field(): look up to 9 tiles that way for another generator, through nothing dense (walls,
    ///     closed doors, the singularity generator); if it's on, lay fields between and join the two.
    /// </summary>
    private void SetupField(Entity<VgFieldGeneratorComponent> ent, Direction dir)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;
        var step = dir.ToIntVec();
        var origin = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var tile = origin;
        Entity<VgFieldGeneratorComponent>? other = null;
        var steps = 0;
        for (var dist = 0; dist <= 9; dist++)
        {
            tile += step;
            var found = false;
            var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
            while (anchored.MoveNext(out var e))
            {
                if (TryComp<VgFieldGeneratorComponent>(e.Value, out var g))
                {
                    other = (e.Value, g);
                    found = true;
                    break;
                }
            }

            if (found)
                break;
            if (Dense(gridUid, grid, tile))
                return;
            steps++;
        }

        if (other is not { } target || target.Comp.Active == 0)
            return;

        tile = origin;
        var rotation = dir.ToAngle();
        for (var i = 0; i < steps; i++)
        {
            tile += step;
            if (FieldOn(gridUid, grid, tile))
                continue;
            var field = Spawn(FieldProto, _map.GridTileToLocal(gridUid, grid, tile));
            _transform.SetLocalRotation(field, rotation);
            var comp = EnsureComp<VgContainmentFieldComponent>(field);
            comp.Generator1 = ent;
            comp.Generator2 = target;
            ent.Comp.Fields.Add(field);
            target.Comp.Fields.Add(field);
        }

        if (!ent.Comp.Connected.Contains(target))
            ent.Comp.Connected.Add(target);
        if (!target.Comp.Connected.Contains(ent))
            target.Comp.Connected.Add(ent);
        UpdateAppearance(target);
    }

    /// <summary>vg13 T.density, or a dense door or singularity generator on it.</summary>
    private bool Dense(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var e))
        {
            if (TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(e.Value, out var body) && body.CanCollide && body.Hard
                && (HasComp<DoorComponent>(e.Value) || HasComp<VgSingularityGeneratorComponent>(e.Value)
                    || (body.CollisionLayer & (int) Content.Shared.Physics.CollisionGroup.WallLayer) == (int) Content.Shared.Physics.CollisionGroup.WallLayer))
                return true;
        }

        return false;
    }

    private bool FieldOn(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var e))
        {
            if (HasComp<VgContainmentFieldComponent>(e.Value))
                return true;
        }

        return false;
    }

    /// <summary>vg13 cleanup(): its fields go, and the generators it was joined to clean up too.</summary>
    public void Cleanup(Entity<VgFieldGeneratorComponent> ent)
    {
        var gen = ent.Comp;
        if (gen.CleanUp)
            return;
        gen.CleanUp = true;
        foreach (var field in gen.Fields)
        {
            QueueDel(field);
        }

        gen.Fields.Clear();
        foreach (var other in gen.Connected.ToArray())
        {
            if (!TryComp<VgFieldGeneratorComponent>(other, out var otherGen))
                continue;
            otherGen.Connected.Remove(ent);
            Cleanup((other, otherGen));
        }

        gen.Connected.Clear();
        gen.CleanUp = false;
        if (!TerminatingOrDeleted(ent))
            UpdateAppearance(ent);
    }

    /// <summary>vg13 containment_field Destroy(): a field gone takes down both its generators' fields.</summary>
    private void OnFieldShutdown(Entity<VgContainmentFieldComponent> ent, ref ComponentShutdown args)
    {
        foreach (var genUid in new[] { ent.Comp.Generator1, ent.Comp.Generator2 })
        {
            if (TryComp<VgFieldGeneratorComponent>(genUid, out var gen) && !gen.CleanUp && gen.Fields.Contains(ent))
                Cleanup((genUid, gen));
        }
    }

    /// <summary>vg13 containment_field attack_hand().</summary>
    private void OnFieldTouched(Entity<VgContainmentFieldComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Shock(ent, args.User);
    }

    /// <summary>vg13 HasProximity(): coming up next to it, people are shocked half the time, silicons 40%.</summary>
    private void OnFieldNear(Entity<VgContainmentFieldComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        if (!HasComp<MobStateComponent>(other))
            return;
        var chance = HasComp<SiliconLawBoundComponent>(other) ? 0.4f : 0.5f;
        if (_random.Prob(chance))
            Shock(ent, other);
    }

    /// <summary>vg13 containment_field shock(): 30 to 40, and people are thrown clear.</summary>
    private void Shock(Entity<VgContainmentFieldComponent> ent, EntityUid user)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextShock)
            return;
        if (!Exists(ent.Comp.Generator1) || !Exists(ent.Comp.Generator2))
        {
            QueueDel(ent);
            return;
        }

        ent.Comp.NextShock = now + ShockCooldown;
        var damage = Math.Min(_random.Next(30, 41), _random.Next(30, 41));
        _electrocution.TryDoElectrocution(user, ent, damage, TimeSpan.FromSeconds(2), true);
        if (HasComp<SiliconLawBoundComponent>(user))
            return;
        var away = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(ent);
        if (away.LengthSquared() < 0.01f)
            away = Transform(ent).LocalRotation.ToWorldVec();
        _tileMovement.ThrowAt(user, away, 200, 4);
    }
}
