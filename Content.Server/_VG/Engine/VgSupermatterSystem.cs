// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Atmos;
using Content.Server._VG.Explosion;
using Content.Server._VG.NanoUI;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._VG.Engine;
using Content.Shared._VG.Movement;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Radiation;
using Content.Shared._VG.Security;
using Content.Shared._VG.Status;
using Content.Shared.Atmos;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Radio;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Engine;

/// <summary>
///     vg13's supermatter (modules/supermatter/supermatter.dm), processed every 2 s while it sits on a floor in air.
///     Emitter beams on it add 2 × their damage to its power. It breathes a share of its tile's air: air hotter than
///     800 K damages it ((T - 800) / 150 a tick) and cooler air mends it; oxygen beyond four times the nitrogen makes
///     power from the heat (more with a nearly pure mix, and with radon); it heats what it breathed by its power / 10
///     (less with cryotheum), adds plasma and oxygen and gives it back. Without air its power is capped and the excess
///     damages it. It irradiates the living around it, makes those who see it without mesons hallucinate, pulses the
///     radiation collectors and AME jars within 15 tiles, and loses (power / loss modifier)³ a tick. Past its warning
///     point it warns over the common channel every 30 s; past its explosion point it irradiates everyone on the map
///     and explodes with an EMP. Touching it, walking or throwing something into it dusts that (+200 power, +400 for the
///     living) and irradiates everyone within 10 tiles; another supermatter makes it explode. Bullets damage it, other
///     shots power it. A multitool sets its ID tag.
/// </summary>
public sealed class VgSupermatterSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private Content.Server._VG.Areas.VgAreaSystem _areas = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private VgCascadeSystem _cascade = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PointLightSystem _light = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgAntimatterSystem _antimatter = default!;
    [Dependency] private VgEmitterSystem _emitters = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private VgIdTagMultitoolSystem _idTags = default!;
    [Dependency] private VgNanoUiSystem _nano = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgRadCollectorSystem _collectors = default!;
    [Dependency] private VgRadiationSystem _radiation = default!;
    [Dependency] private VgSingularitySystem _singularity = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly TimeSpan ProcessTime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan WarningDelay = TimeSpan.FromSeconds(30);

    private const float NitrogenRetardationFactor = 4;
    private const float ThermalReleaseModifier = 10;
    private const float PlasmaReleaseModifier = 1500;
    private const float OxygenReleaseModifier = 750;
    private const float ReactionPowerModifier = 1.1f;
    private const float RadonExcitationFactor = 1;
    private const float CryotheumDampingFactor = 3;
    private const float DetonationRads = 200;
    private const float DetonationHallucination = 600;
    /// <summary>vg13 config_bullet_energy.</summary>
    private const float BulletEnergy = 2;
    /// <summary>vg13 config_hallucination_power.</summary>
    private const float HallucinationPower = 0.1f;
    /// <summary>vg13 beam projectile damage, for hitscan shots, which carry none here.</summary>
    private const float LaserDamage = 30;
    private const float CellVolume = Atmospherics.CellVolume;

    private static readonly SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VG/Effects/supermatter.ogg");
    private static readonly SoundSpecifier Delamination = new SoundPathSpecifier("/Audio/_VG/Effects/delamination.ogg");
    private static readonly EntProtoId Remains = "Ash";
    private static readonly EntProtoId Announcer = "VgSupermatterAnnouncer";
    private static readonly ProtoId<RadioChannelPrototype> Common = "Common";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSupermatterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgSupermatterComponent, ActivateInWorldEvent>(OnTouch);
        SubscribeLocalEvent<VgSupermatterComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgSupermatterComponent, VgBumpedEvent>(OnBumped);
        SubscribeLocalEvent<VgSupermatterComponent, ThrowHitByEvent>(OnThrowHit);
        SubscribeLocalEvent<VgSupermatterComponent, ProjectileReflectAttemptEvent>(OnProjectile);
        SubscribeLocalEvent<VgSupermatterComponent, HitScanReflectAttemptEvent>(OnHitscan);
        SubscribeLocalEvent<VgSupermatterComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<VgSupermatterMonitorComponent, InteractUsingEvent>((uid, _, args) => _idTags.TryRetag(uid, ref args));
        SubscribeLocalEvent<VgSupermatterMonitorComponent, VgNanoDataEvent>(OnMonitorData);
        SubscribeLocalEvent<VgSupermatterMonitorComponent, VgNanoActionEvent>(OnMonitorAction);
    }

    private void OnMapInit(Entity<VgSupermatterComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ProcessTime;
    }

    /// <summary>vg13 stability(): damage as a percentage of the explosion point.</summary>
    public static float Instability(VgSupermatterComponent comp)
    {
        return MathF.Round(comp.Damage / comp.ExplosionPoint * 100);
    }

    /// <summary>A silicon's or ghost's look (vg13 attack_ai()), here on examine.</summary>
    private void OnExamined(Entity<VgSupermatterComponent> ent, ref ExaminedEvent args)
    {
        if (!HasComp<Content.Shared.Silicons.Borgs.Components.BorgChassisComponent>(args.Examiner) &&
            !HasComp<Content.Shared.Ghost.Components.GhostComponent>(args.Examiner))
        {
            return;
        }
        args.PushMarkup(Loc.GetString("vg-supermatter-examine", ("instability", Instability(ent.Comp)),
            ("damage", MathF.Round(ent.Comp.Damage, 2)), ("power", MathF.Round(ent.Comp.Power, 2)),
            ("thermal", VgRadCollectorSystem.FormatWatts(ent.Comp.ThermalPower))));
    }

    #region Process

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgSupermatterComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessTime;
            Process((uid, comp));
        }
    }

    /// <summary>Its tile's air, or null where vg13's process() doesn't run (in a crate, in space).</summary>
    private GasMixture? Air(EntityUid uid)
    {
        if (_container.IsEntityInContainer(uid) || Transform(uid).GridUid == null)
            return null;
        var air = _atmos.GetContainingMixture(uid, excite: true);
        return air == null || air.Immutable ? null : air;
    }

    /// <summary>vg13 process().</summary>
    private void Process(Entity<VgSupermatterComponent> ent)
    {
        var c = ent.Comp;
        if (c.Exploded || Air(ent) is not { } env)
            return;

        var emitterPower = _emitters.BeamDamageOn(ent) * BulletEnergy;

        if (c.Damage > c.WarningPoint)
        {
            Warn(ent);
            if (c.Damage > c.ExplosionPoint)
            {
                Detonate(ent);
                return;
            }
        }

        var removed = env.RemoveVolume(c.GasEfficiency * CellVolume);
        var radonFactor = 1 + removed.GetMoles(Gas.Radon) * RadonExcitationFactor;
        var cryoDamping = 1 / (removed.GetMoles(Gas.Cryotheum) / CryotheumDampingFactor + 1);
        c.Power += emitterPower * radonFactor;

        if (removed.TotalMoles <= 0)
        {
            c.Damage += MathF.Max((c.Power - 1600) / 10, 0);
            c.Power = MathF.Min(c.Power, 1600);
            return;
        }

        c.DamageArchived = c.Damage;
        c.Damage = MathF.Max(c.Damage + (removed.Temperature - 800) / 150, 0);
        // A pure oxygen mix is the best reaction; nitrogen holds it back.
        var oxygen = Math.Clamp((removed.GetMoles(Gas.Oxygen) - removed.GetMoles(Gas.Nitrogen) * NitrogenRetardationFactor)
            / Atmospherics.MolesCellStandard, 0, 1);
        var glow = oxygen > 0.8f;
        _appearance.SetData(ent, VgSupermatterVisuals.Glow, glow);
        var tempFactor = glow ? 100f : 60f;
        c.Power = MathF.Max(radonFactor * (removed.Temperature * tempFactor / Atmospherics.T0C * oxygen) + c.Power, 0);

        // vg13 transfer_energy(): emitted_harvestable_radiation().
        var at = _transform.GetMapCoordinates(ent);
        _collectors.Pulse(at, c.Power, 15);
        _antimatter.Pulse(at, c.Power, 15);
        c.LastTemperature = removed.Temperature;
        c.LastOxygen = oxygen;

        var deviceEnergy = c.Power * ReactionPowerModifier;
        var before = removed.Temperature;
        removed.Temperature += cryoDamping * (deviceEnergy / ThermalReleaseModifier);
        removed.Temperature = Math.Clamp(removed.Temperature, 0, 1000 + 1500 * cryoDamping);
        c.ThermalPower = (removed.Temperature - before) * _atmos.GetHeatCapacity(removed, true);

        removed.AdjustMoles(Gas.Plasma, MathF.Max(deviceEnergy / PlasmaReleaseModifier, 0));
        removed.AdjustMoles(Gas.Oxygen, MathF.Max((deviceEnergy + removed.Temperature - Atmospherics.T0C) / OxygenReleaseModifier, 0));
        _atmos.Merge(env, removed);

        // Those who see it without mesons hallucinate.
        var seeRange = MathF.Min(7, MathF.Round(MathF.Pow(c.Power, 0.25f)));
        foreach (var mob in _lookup.GetEntitiesInRange<VgStatusComponent>(at, seeRange))
        {
            if (_singularity.Mesons(mob) || !_examine.InRangeUnOccluded(mob, ent.Owner, seeRange + 0.5f))
                continue;
            var dist = Distance(mob, at);
            var target = MathF.Min(200, _status.GetHallucination(mob) + c.Power * HallucinationPower * MathF.Sqrt(1 / MathF.Max(1, dist)));
            _status.AddHallucination(mob, target - _status.GetHallucination(mob));
        }

        var radRange = MathF.Round(MathF.Pow(c.Power / 100, 0.25f));
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(at, radRange + 0.5f))
            _radiation.Irradiate(mob.Owner, c.Power / 50 * MathF.Sqrt(1 / MathF.Max(Distance(mob, at), 1)));

        c.Power = MathF.Max(0, c.Power - MathF.Pow(c.Power / c.PowerLossModifier, 3));

        var light = MathF.Round(Math.Clamp(c.Power / c.MaxPower, 0, 1) * c.MaxLuminosity);
        _light.SetEnabled(ent, light > 0);
        _light.SetRadius(ent, MathF.Max(light, 1));
        _light.SetEnergy(ent, light / 2);
    }

    /// <summary>vg13 get_dist(): tiles, the larger of the two axes.</summary>
    private float Distance(EntityUid uid, MapCoordinates from)
    {
        var d = _transform.GetMapCoordinates(uid).Position - from.Position;
        return MathF.Round(MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Y)));
    }

    /// <summary>vg13's radio warnings, every 30 s while it's past its warning point.</summary>
    private void Warn(Entity<VgSupermatterComponent> ent)
    {
        var c = ent.Comp;
        var now = _timing.CurTime;
        if (c.LastWarning is { } last && now - last < WarningDelay)
            return;

        var stability = Instability(c);
        string message;
        var offset = TimeSpan.Zero;
        if (c.Damage >= c.DamageArchived)
        {
            if (c.Damage > c.EmergencyPoint)
            {
                message = Loc.GetString("vg-supermatter-emergency", ("name", c.ShortName.ToUpperInvariant()), ("stability", stability));
            }
            else
            {
                message = Loc.GetString("vg-supermatter-danger", ("name", c.ShortName), ("stability", stability));
                offset = TimeSpan.FromSeconds(15);
            }
        }
        else
        {
            message = Loc.GetString("vg-supermatter-safe", ("name", c.ShortName), ("stability", stability));
        }
        c.LastWarning = now - offset;

        if (!_proto.TryIndex(Common, out var channel))
        {
            Log.Error("No common radio channel for the supermatter's warnings.");
            return;
        }
        var announcer = SpawnAtPosition(Announcer, Transform(ent).Coordinates);
        _meta.SetEntityName(announcer, Loc.GetString("vg-supermatter-monitor-name", ("name", c.ShortName)));
        _radio.SendRadioMessage(announcer, message, channel, announcer);
        QueueDel(announcer);
    }

    /// <summary>vg13 process() past the explosion point, and explode().</summary>
    public void Detonate(Entity<VgSupermatterComponent> ent, EntityUid? user = null)
    {
        var c = ent.Comp;
        if (c.Exploded)
            return;
        c.Exploded = true;
        var at = _transform.GetMapCoordinates(ent);

        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var mob, out _, out var xform))
        {
            if (xform.MapID != at.MapId)
                continue;
            var falloff = MathF.Sqrt(1 / (Distance(mob, at) + 1));
            if (HasComp<VgStatusComponent>(mob))
            {
                _status.AddHallucination(mob, Math.Clamp(DetonationHallucination * falloff, 50, 300));
            }
            _radiation.Irradiate(mob, DetonationRads * falloff);
        }

        // vg13 shard explode(): everyone hears it.
        _audio.PlayGlobal(Delamination, Filter.BroadcastMap(at.MapId), true);
        // vg13 explode(): a supermatter sea where it was, and the universe starts to end.
        _cascade.Start(at);
        var power = c.ExplosionPower;
        _explosion.Explode(at, power, power * 2, power * 3, user);
        _emp.EmpPulse(at, 100, 50000, TimeSpan.FromSeconds(60));
        QueueDel(ent);
    }

    #endregion

    #region Touching it

    /// <summary>vg13 attack_hand().</summary>
    private void OnTouch(Entity<VgSupermatterComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;
        args.Handled = true;
        var user = args.User;
        _vgPopup.Visible(user, Loc.GetString("vg-supermatter-touch", ("user", user), ("target", ent)),
            Loc.GetString("vg-supermatter-touch-self", ("target", ent)), null);
        _audio.PlayPvs(Sound, ent);
        Consume(ent, user);
    }

    /// <summary>vg13 attackby(): a multitool sets its ID tag; anything else touched to it is dust.</summary>
    private void OnInteractUsing(Entity<VgSupermatterComponent> ent, ref InteractUsingEvent args)
    {
        _idTags.TryRetag(ent, ref args);
        if (args.Handled)
            return;
        args.Handled = true;
        var user = args.User;
        var used = args.Used;
        _vgPopup.Visible(user, Loc.GetString("vg-supermatter-item", ("user", user), ("item", used), ("target", ent)),
            Loc.GetString("vg-supermatter-item-self", ("item", used), ("target", ent)), null);
        _audio.PlayPvs(Sound, ent);
        _hands.TryDrop(user, used);
        Consume(ent, used);
        _radiation.Irradiate(user, 50);
    }

    /// <summary>vg13 Bumped(): walked or pushed into it.</summary>
    private void OnBumped(Entity<VgSupermatterComponent> ent, ref VgBumpedEvent args)
    {
        args.Handled = true;
        Hit(ent, args.Bumper);
    }

    /// <summary>vg13 Bumped() by a thrown thing.</summary>
    private void OnThrowHit(Entity<VgSupermatterComponent> ent, ref ThrowHitByEvent args)
    {
        Hit(ent, args.Thrown);
    }

    private void Hit(Entity<VgSupermatterComponent> ent, EntityUid other)
    {
        if (TerminatingOrDeleted(other) || ent.Comp.Exploded)
            return;
        if (TryComp<VgSupermatterComponent>(other, out var otherComp))
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-supermatter-resonance", ("target", ent), ("other", other)), null, null);
            _audio.PlayPvs(Sound, ent);
            Detonate(ent);
            return;
        }
        if (HasComp<MobStateComponent>(other))
        {
            _vgPopup.Visible(other, Loc.GetString("vg-supermatter-slam", ("user", other), ("target", ent)),
                Loc.GetString("vg-supermatter-slam-self", ("target", ent)), null);
        }
        else
        {
            _vgPopup.Visible(other, Loc.GetString("vg-supermatter-smack", ("item", other), ("target", ent)), null, null);
        }
        _audio.PlayPvs(Sound, ent);
        Consume(ent, other);
    }

    /// <summary>vg13 Consume(): the living are dust, things are gone; everyone near is irradiated.</summary>
    public void Consume(Entity<VgSupermatterComponent> ent, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return;
        var at = _transform.GetMapCoordinates(ent);
        if (HasComp<MobStateComponent>(target))
            ent.Comp.Power += 200;
        Dust(ent, target);
        ent.Comp.Power += 200;

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(at, 10.5f))
        {
            if (mob.Owner == target)
                continue;
            _radiation.Irradiate(mob.Owner, 75 * MathF.Sqrt(1 / (Distance(mob, at) + 1)));
            _vgPopup.Self(mob, Loc.GetString("vg-supermatter-radiation-burns", ("target", ent)), null);
        }
    }

    /// <summary>vg13 supermatter_act(): the living turn to ash, things are gone.</summary>
    public void Dust(EntityUid source, EntityUid target)
    {
        if (TerminatingOrDeleted(target))
            return;
        if (HasComp<MobStateComponent>(target))
        {
            Log.Info($"{ToPrettyString(target)} was dusted by {ToPrettyString(source)}.");
            SpawnAtPosition(Remains, Transform(target).Coordinates);
        }
        QueueDel(target);
    }

    /// <summary>vg13 bullet_act(): bullets damage it, other shots power it.</summary>
    private void OnProjectile(Entity<VgSupermatterComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (Air(ent) == null)
            return;
        var damage = args.Component.Damage;
        var total = damage.GetTotal().Float();
        if (damage.DamageDict.TryGetValue("Brute", out var brute) && brute > 0)
            ent.Comp.Damage += total * BulletEnergy;
        else
            ent.Comp.Power += total * BulletEnergy;
    }

    private void OnHitscan(Entity<VgSupermatterComponent> ent, ref HitScanReflectAttemptEvent args)
    {
        if (Air(ent) != null)
            ent.Comp.Power += LaserDamage * BulletEnergy;
    }

    #endregion

    #region Monitor

    /// <summary>The supermatter with the monitor's id_tag on its map (vg13 links by radio).</summary>
    private Entity<VgSupermatterComponent>? Linked(EntityUid monitor)
    {
        var tag = CompOrNull<VgIdTagComponent>(monitor)?.IdTag;
        if (string.IsNullOrEmpty(tag))
            return null;
        var map = Transform(monitor).MapID;
        var query = EntityQueryEnumerator<VgSupermatterComponent, VgIdTagComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var id, out var xform))
        {
            if (id.IdTag == tag && xform.MapID == map && !comp.Exploded)
                return (uid, comp);
        }
        return null;
    }

    private string AreaName(EntityUid uid)
    {
        return _areas.GetArea(uid)?.Name ?? Loc.GetString("vg-supermatter-unknown-area");
    }

    private void OnMonitorData(Entity<VgSupermatterMonitorComponent> ent, ref VgNanoDataEvent args)
    {
        var map = Transform(ent).MapID;
        var list = new List<object>();
        if (ent.Comp.ListScreen)
        {
            var query = EntityQueryEnumerator<VgSupermatterComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var comp, out var xform))
            {
                if (xform.MapID != map || comp.Exploded)
                    continue;
                list.Add(new { Type = Name(uid), Id = CompOrNull<VgIdTagComponent>(uid)?.IdTag ?? "", Location = AreaName(uid) });
            }
        }

        object? linked = null;
        if (Linked(ent) is { } sm)
        {
            var inAir = Air(sm) != null;
            linked = new
            {
                Id = CompOrNull<VgIdTagComponent>(sm)?.IdTag ?? "",
                Location = AreaName(sm),
                Temperature = MathF.Round(sm.Comp.LastTemperature),
                Stability = Instability(sm.Comp),
                Thermal = VgRadCollectorSystem.FormatWatts(sm.Comp.ThermalPower),
                Dps = inAir ? MathF.Round((sm.Comp.LastTemperature - 800) / 150, 2) : 0,
                Oxygen = inAir ? MathF.Round(sm.Comp.LastOxygen * 100) : 0,
            };
        }
        args.Data = new { Screen = ent.Comp.ListScreen, Linked = linked, SmList = list };
    }

    private void OnMonitorAction(Entity<VgSupermatterMonitorComponent> ent, ref VgNanoActionEvent args)
    {
        if (args.Action == "list")
            ent.Comp.ListScreen = !ent.Comp.ListScreen;
    }

    /// <summary>vg13 get_sm_sensor_data: damage, instability or power of the supermatter with this id_tag on the grid's map.</summary>
    public float? SensorValue(EntityUid console, string tag, string field)
    {
        if (tag.Length == 0)
            return null;
        var map = Transform(console).MapID;
        var query = EntityQueryEnumerator<VgSupermatterComponent, VgIdTagComponent, TransformComponent>();
        while (query.MoveNext(out _, out var comp, out var id, out var xform))
        {
            if (id.IdTag != tag || xform.MapID != map)
                continue;
            return field switch
            {
                "damage" => comp.Damage,
                "instability" => Instability(comp),
                "power" => comp.Power,
                _ => null,
            };
        }
        return null;
    }

    public List<string> Tags(EntityUid console)
    {
        var map = Transform(console).MapID;
        var tags = new SortedSet<string>();
        var query = EntityQueryEnumerator<VgSupermatterComponent, VgIdTagComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var id, out var xform))
        {
            if (id.IdTag.Length > 0 && xform.MapID == map)
                tags.Add(id.IdTag);
        }
        return tags.ToList();
    }

    #endregion
}
