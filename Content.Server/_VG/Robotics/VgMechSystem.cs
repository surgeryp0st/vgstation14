using System.Linq;
using System.Numerics;
using Content.Server._VG.Explosion;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Robotics;
using Content.Shared._VG.Status;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Robotics;

/// <summary>
///     vg13 /obj/mecha (code/modules/mecha/mecha.dm, combat/combat.dm): stepping and turning on step_in and the cell,
///     punching what the pilot clicks, vg13's damage absorption and deflection, and the wreckage it leaves
///     (mecha_wreckage.dm), salvaged with a welder, wirecutters and a crowbar.
/// </summary>
public sealed partial class VgMechSystem : SharedVgMechSystem
{
    /// <summary>A vg13 cell unit in joules.</summary>
    public const float CellUnit = 0.72f;

    /// <summary>vg13 MECHA_MELEE_DELAY: deciseconds between punches.</summary>
    private static readonly TimeSpan MeleeDelay = TimeSpan.FromSeconds(1);

    /// <summary>vg13 OCCUPANT_MESSAGE_INTERVAL.</summary>
    private static readonly TimeSpan MessageInterval = TimeSpan.FromSeconds(5);

    private static readonly SoundSpecifier StepSound = new SoundCollectionSpecifier("VgMechStep");
    private static readonly SoundSpecifier TurnSound = new SoundPathSpecifier("/Audio/_VG/mecha/mechturn.ogg");
    private static readonly SoundSpecifier EntrySound = new SoundPathSpecifier("/Audio/_VG/mecha/mechentry.ogg");
    private static readonly SoundSpecifier NominalSound = new SoundPathSpecifier("/Audio/_VG/mecha/nominalsyndi.ogg");

    private static readonly ProtoId<DamageTypePrototype> Brute = VgDamageTranslation.Brute;
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> Welding = "Welding";
    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> Cutting = "Cutting";
    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> Prying = "Prying";

    /// <summary>vg13 welder_salvage and wirecutters_salvage of every wreckage, one of each made by new type().</summary>
    private static readonly EntProtoId[] WelderBase = ["SheetPlasteel1", "SheetSteel1", "PartRodMetal1"];
    private static readonly EntProtoId[] WirecuttersBase = ["CableApcStack1"];

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDestructibleSystem _destructible = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgMechComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgMechComponent, VgMechMoveEvent>(OnMove);
        SubscribeLocalEvent<VgMechComponent, VehicleOperatorSetEvent>(OnOperatorSet);
        SubscribeLocalEvent<VgMechComponent, DamageModifyEvent>(OnDamageModify);
        SubscribeLocalEvent<VgMechComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<VgMechComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<VgMechWreckageComponent, ExaminedEvent>(OnWreckageExamined);
        SubscribeLocalEvent<VgMechWreckageComponent, InteractUsingEvent>(OnWreckageInteractUsing);
        SubscribeLocalEvent<VgMechWreckageComponent, VgMechSalvageWeldDoAfterEvent>((uid, comp, args) => Salvage((uid, comp), args, Welding));
        SubscribeLocalEvent<VgMechWreckageComponent, VgMechSalvageCutDoAfterEvent>((uid, comp, args) => Salvage((uid, comp), args, Cutting));
        SubscribeLocalEvent<VgMechWreckageComponent, VgMechSalvagePryDoAfterEvent>((uid, comp, args) => Salvage((uid, comp), args, Prying));
    }

    private void OnMapInit(Entity<VgMechComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, VgMechVisuals.Occupied, false);
    }

    #region Power

    /// <summary>vg13 get_charge(): the cell's charge in vg13 units, or null without a cell.</summary>
    public float? Charge(EntityUid mech)
    {
        if (!_cell.TryGetBatteryFromSlot(mech, out var battery))
            return null;
        return _battery.GetCharge(battery.Value.AsNullable()) / CellUnit;
    }

    /// <summary>vg13 has_charge().</summary>
    public bool HasCharge(EntityUid mech, float amount)
    {
        return Charge(mech) is { } charge && charge >= amount;
    }

    /// <summary>vg13 use_power(): takes what it can of <paramref name="amount"/> (vg13 units).</summary>
    public bool UsePower(EntityUid mech, float amount)
    {
        if (!_cell.TryGetBatteryFromSlot(mech, out var battery) || Charge(mech) is not > 0)
            return false;

        var joules = Math.Min(amount * CellUnit, _battery.GetCharge(battery.Value.AsNullable()));
        _battery.TryUseCharge(battery.Value.AsNullable(), joules);
        return true;
    }

    #endregion

    #region Movement

    /// <summary>
    ///     vg13 dyndomove(): with charge for a step, it turns to face a new way (unless its direction is locked) or
    ///     steps, then waits out step_in.
    /// </summary>
    private void OnMove(Entity<VgMechComponent> ent, ref VgMechMoveEvent args)
    {
        if (Pilot(ent) is not { } pilot || _mobState.IsIncapacitated(pilot))
            return;
        if (!HasCharge(ent, ent.Comp.StepEnergyDrain))
            return;

        var delay = _tile.Deciseconds(ent.Comp.StepIn);
        var facing = Transform(ent).LocalRotation.GetCardinalDir();
        if (args.Dir != facing && !ent.Comp.LockDir)
        {
            // vg13 mechturn().
            _tile.FaceTo(ent, args.Dir);
            _audio.PlayPvs(TurnSound, ent, Volume(0.4f));
        }
        else
        {
            // vg13 mechstep(): a locked direction keeps the facing.
            if (!_tile.Step(ent, args.Dir, delay))
                return;
            if (ent.Comp.LockDir)
                _tile.FaceTo(ent, facing);
            _audio.PlayPvs(StepSound, ent, Volume(0.4f));
        }

        UsePower(ent, ent.Comp.StepEnergyDrain);
        args.Delay = delay;
    }

    #endregion

    #region Pilot

    public EntityUid? Pilot(EntityUid mech)
    {
        return CompOrNull<VehicleComponent>(mech)?.Operator;
    }

    /// <summary>
    ///     vg13 moved_inside() and go_out(): the cockpit opens and closes, it faces dir_in, and a pilot getting in hears
    ///     it start.
    /// </summary>
    private void OnOperatorSet(Entity<VgMechComponent> ent, ref VehicleOperatorSetEvent args)
    {
        _appearance.SetData(ent, VgMechVisuals.Occupied, args.NewOperator != null);
        _tile.FaceTo(ent, ent.Comp.DirIn);
        if (args.NewOperator is { } pilot)
        {
            _audio.PlayPvs(EntrySound, ent, Volume(0.5f).WithVariation(0.1f));
            _audio.PlayEntity(NominalSound, pilot, pilot, Volume(0.5f));
        }
    }

    /// <summary>vg13 occupant_message().</summary>
    private void OccupantMessage(Entity<VgMechComponent> ent, string message, bool preventSpam = false, PopupType type = PopupType.Small)
    {
        if (Pilot(ent) is not { } pilot)
            return;
        if (preventSpam && _timing.CurTime - ent.Comp.LastMessage <= MessageInterval)
            return;

        _vgPopup.Self(pilot, message, null, type);
        ent.Comp.LastMessage = _timing.CurTime;
    }

    #endregion

    #region Clicks

    /// <summary>
    ///     vg13 click_action(): the exosuit acts on what's in front of it (a click behind it does nothing). Next to it
    ///     that's a punch (melee_action()); further away it needs ranged equipment.
    /// </summary>
    protected override void PilotClick(EntityUid pilot, Entity<VgMechComponent> mech, EntityCoordinates coordinates, EntityUid? target)
    {
        if (_mobState.IsIncapacitated(pilot) || Charge(mech) is not > 0)
            return;
        if (target is not { } clicked || clicked == mech.Owner || Deleted(clicked))
            return;

        var delta = TileDelta(mech, clicked);
        if (delta != Vector2i.Zero && !Faces(mech, delta))
            return;

        // Further than a tile away needs ranged equipment (not ported yet).
        if (Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) > 1)
            return;

        MeleeAction(pilot, mech, clicked);
    }

    /// <summary>vg13 get_dir(src, target) as tiles on the exosuit's grid.</summary>
    private Vector2i TileDelta(EntityUid mech, EntityUid target)
    {
        var mechXform = Transform(mech);
        var frame = mechXform.GridUid is { } grid ? _transform.GetWorldRotation(grid) : Angle.Zero;
        var diff = (-frame).RotateVec(_transform.GetWorldPosition(target) - _transform.GetWorldPosition(mechXform));
        return new Vector2i((int) MathF.Round(diff.X), (int) MathF.Round(diff.Y));
    }

    /// <summary>vg13 <c>dir_to_target &amp; src.dir</c>: the target is on the side it faces.</summary>
    private bool Faces(EntityUid mech, Vector2i delta)
    {
        return Transform(mech).LocalRotation.GetCardinalDir() switch
        {
            Direction.North => delta.Y > 0,
            Direction.South => delta.Y < 0,
            Direction.East => delta.X > 0,
            Direction.West => delta.X < 0,
            _ => false,
        };
    }

    /// <summary>
    ///     vg13 melee_action(): on harm intent a mob is punched (rand(force/2, force) brute to the chest or head, knocked
    ///     back, half the time paralysed a moment); otherwise it's pushed out of the way. Windows, grilles, walls and
    ///     other exosuits take the fist's force; a wall may give way to a combat exosuit.
    /// </summary>
    private void MeleeAction(EntityUid pilot, Entity<VgMechComponent> mech, EntityUid target)
    {
        if (_timing.CurTime < mech.Comp.NextMelee || !_interaction.InRangeUnobstructed(mech.Owner, target))
            return;

        if (HasComp<MobStateComponent>(target))
        {
            var away = (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(mech)).GetDir();
            if (CompOrNull<VgIntentComponent>(pilot)?.Intent == VgIntent.Harm)
            {
                _audio.PlayPvs(mech.Comp.PunchSound, mech, Volume(0.5f).WithVariation(0.1f));
                _tile.Step(target, away, _tile.Deciseconds(2));
                if (_random.Prob(0.5f))
                    _status.Paralyse(target, 1);

                var amount = _random.NextFloat(mech.Comp.Force / 2, mech.Comp.Force);
                var zone = _random.Pick(new[] { "chest", "chest", "chest", "head" });
                var damage = new DamageSpecifier(_proto.Index(Brute), FixedPoint2.New(amount)).WithVgZone(zone);
                _damageable.TryChangeDamage(target, damage, origin: pilot);
                OccupantMessage(mech, Loc.GetString("vg-mech-hit-self", ("target", target)));
                _vgPopup.Visible(mech, Loc.GetString("vg-mech-hit-others", ("mech", mech.Owner), ("target", target)), null, null,
                    PopupType.MediumCaution);
            }
            else
            {
                _tile.Step(target, away, _tile.Deciseconds(2));
                OccupantMessage(mech, Loc.GetString("vg-mech-push-self", ("target", target)));
                _vgPopup.Visible(mech, Loc.GetString("vg-mech-push-others", ("mech", mech.Owner), ("target", target)), null, null);
            }

            mech.Comp.NextMelee = _timing.CurTime + MeleeDelay;
            return;
        }

        var wall = HasComp<Content.Shared.Wall.WallComponent>(target);
        if (!wall && !Punchable(target))
            return;

        _audio.PlayPvs(mech.Comp.PunchSound, mech, Volume(0.5f).WithVariation(0.1f));
        OccupantMessage(mech, Loc.GetString("vg-mech-hit-self", ("target", target)));
        _vgPopup.Visible(mech, Loc.GetString("vg-mech-hit-others", ("mech", mech.Owner), ("target", target)), null, null,
            PopupType.MediumCaution);
        if (!wall)
        {
            var damage = new DamageSpecifier(_proto.Index(Brute), FixedPoint2.New(mech.Comp.Force))
                .WithVgAttack(VgArmorType.Melee, null);
            _damageable.TryChangeDamage(target, damage, origin: pilot);
        }
        else if (_random.Prob(0.05f))
        {
            // vg13 dismantle_wall(): MECHA_FORCE_COMBAT or more.
            if (mech.Comp.Force >= 30)
            {
                OccupantMessage(mech, Loc.GetString("vg-mech-smash-wall-self"));
                _vgPopup.Visible(mech, Loc.GetString("vg-mech-smash-wall-others", ("mech", mech.Owner)), null, null, PopupType.LargeCaution);
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/break_stone.ogg"), mech, Volume(0.5f));
                _destructible.DestroyEntity(target);
            }
            else
            {
                OccupantMessage(mech, Loc.GetString("vg-mech-wall-wont-break", ("target", target)));
            }
        }

        mech.Comp.NextMelee = _timing.CurTime + MeleeDelay;
    }

    /// <summary>vg13 destroyable_obj: exosuits, windows and grilles (walls are handled apart).</summary>
    private bool Punchable(EntityUid target)
    {
        if (HasComp<VgMechComponent>(target) || _tag.HasTag(target, WindowTag))
            return true;

        return MetaData(target).EntityPrototype is { } proto &&
               _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => p.ID == "Grille");
    }

    #endregion

    #region Damage

    /// <summary>
    ///     vg13 dynbulletdamage() and absorbDamage(): a projectile may be deflected (deflect_chance); what gets through
    ///     is multiplied by damage_absorption for its kind (bullet, laser, energy, bomb; otherwise brute or fire).
    /// </summary>
    private void OnDamageModify(Entity<VgMechComponent> ent, ref DamageModifyEvent args)
    {
        var armor = args.Damage.VgArmor;
        if (armor is VgArmorType.Bullet or VgArmorType.Laser or VgArmorType.Energy && _random.Prob(ent.Comp.DeflectChance / 100f))
        {
            OccupantMessage(ent, Loc.GetString("vg-mech-deflect-self"));
            _vgPopup.Visible(ent, Loc.GetString("vg-mech-deflect-others", ("mech", ent.Owner)), null, null, PopupType.SmallCaution);
            args.Damage = new DamageSpecifier();
            return;
        }

        var category = armor switch
        {
            VgArmorType.Bullet => "bullet",
            VgArmorType.Laser => "laser",
            VgArmorType.Energy => "energy",
            VgArmorType.Bomb => "bomb",
            _ => null,
        };

        var result = new DamageSpecifier(args.Damage);
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            var key = category ?? (type == VgDamageTranslation.Burn ? "fire" : "brute");
            result.DamageDict[type] = amount * ent.Comp.DamageAbsorption.GetValueOrDefault(key, 1f);
        }

        args.Damage = result;
    }

    /// <summary>vg13 update_health(): sparks while it holds, destroyed at no health.</summary>
    private void OnDamageChanged(Entity<VgMechComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || TerminatingOrDeleted(ent))
            return;

        if (_damageable.GetTotalDamage((ent.Owner, args.Damageable)) >= ent.Comp.MaxHealth)
            Destroy(ent);
    }

    public float Health(Entity<VgMechComponent> ent)
    {
        var damage = _damageable.GetTotalDamage(ent.Owner).Float();
        return ent.Comp.MaxHealth - damage;
    }

    /// <summary>
    ///     vg13 /obj/mecha/Destroy(): the pilot is thrown out, an enclosed exosuit may explode, and its wreckage is left
    ///     with the cell inside to pry out.
    /// </summary>
    public void Destroy(Entity<VgMechComponent> ent)
    {
        var xform = Transform(ent);
        var coords = xform.Coordinates;
        if (TryComp<ContainerVehicleComponent>(ent, out var seat) && _container.TryGetContainer(ent, seat.ContainerId, out var pilotSlot))
            _container.EmptyContainer(pilotSlot, destination: coords);

        if (ent.Comp.Enclosed && _random.Prob(0.3f))
            _explosion.Explode(_transform.ToMapCoordinates(coords), 0, 0, 1, ent);

        if (ent.Comp.Wreckage is { } wreckageId)
        {
            var wreck = Spawn(wreckageId, coords);
            _transform.SetLocalRotation(wreck, xform.LocalRotation);
            var wreckage = EnsureComp<VgMechWreckageComponent>(wreck);
            RollSalvage(wreckage);
            if (_cell.TryGetBatteryFromSlot(ent.Owner, out var battery))
            {
                var cellUid = battery.Value.Owner;
                _battery.SetCharge(battery.Value.AsNullable(), _random.NextFloat(0, _battery.GetCharge(battery.Value.AsNullable())));
                var crowbar = _container.EnsureContainer<Container>(wreck, "vg-mech-wreckage-salvage");
                _container.Insert(cellUid, crowbar);
            }
        }

        QueueDel(ent);
    }

    #endregion

    private void OnExamined(Entity<VgMechComponent> ent, ref ExaminedEvent args)
    {
        var integrity = Health(ent) / ent.Comp.MaxHealth * 100;
        var line = integrity switch
        {
            >= 85 => "vg-mech-integrity-intact",
            >= 65 => "vg-mech-integrity-slight",
            >= 45 => "vg-mech-integrity-bad",
            >= 25 => "vg-mech-integrity-heavy",
            _ => "vg-mech-integrity-falling",
        };
        args.PushMarkup(Loc.GetString(line));
        if (!ent.Comp.Enclosed && Pilot(ent) is { } pilot)
            args.PushMarkup(Loc.GetString("vg-mech-occupant-visible", ("occupant", pilot)));
    }

    #region Wreckage

    /// <summary>vg13 /obj/effect/decal/mecha_wreckage/New(): the base salvage, then up to two of its parts (40% each).</summary>
    private void RollSalvage(VgMechWreckageComponent comp)
    {
        if (comp.Rolled)
            return;
        comp.Rolled = true;
        comp.WelderSalvage = WelderBase.ToList();
        comp.WirecuttersSalvage = WirecuttersBase.ToList();
        var possible = comp.Parts.ToList();
        for (var i = 0; i < 2; i++)
        {
            if (possible.Count == 0 || !_random.Prob(0.4f))
                continue;
            comp.WelderSalvage.Add(_random.PickAndTake(possible));
        }
    }

    private List<EntityUid> CrowbarSalvage(EntityUid wreck)
    {
        return _container.TryGetContainer(wreck, "vg-mech-wreckage-salvage", out var c) ? c.ContainedEntities.ToList() : new();
    }

    private void OnWreckageExamined(Entity<VgMechWreckageComponent> ent, ref ExaminedEvent args)
    {
        RollSalvage(ent.Comp);
        if (ent.Comp.WelderSalvage is { Count: > 0 })
            args.PushMarkup(Loc.GetString("vg-mech-wreckage-welder"));
        if (ent.Comp.WirecuttersSalvage is { Count: > 0 })
            args.PushMarkup(Loc.GetString("vg-mech-wreckage-wirecutters"));
        if (CrowbarSalvage(ent).Count > 0)
            args.PushMarkup(Loc.GetString("vg-mech-wreckage-crowbar"));
    }

    private void OnWreckageInteractUsing(Entity<VgMechWreckageComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        RollSalvage(ent.Comp);
        if (_tool.HasQuality(args.Used, Welding))
        {
            args.Handled = true;
            if (ent.Comp.WelderSalvage is not { Count: > 0 })
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-mech-wreckage-nothing-cut", ("tool", args.Used)), null);
                return;
            }

            _tool.UseTool(args.Used, args.User, ent, 0, Welding, new VgMechSalvageWeldDoAfterEvent(), fuel: 1);
        }
        else if (_tool.HasQuality(args.Used, Cutting))
        {
            args.Handled = true;
            if (ent.Comp.WirecuttersSalvage is not { Count: > 0 })
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-mech-wreckage-nothing-cut", ("tool", args.Used)), null);
                return;
            }

            _tool.UseTool(args.Used, args.User, ent, 0, Cutting, new VgMechSalvageCutDoAfterEvent());
        }
        else if (_tool.HasQuality(args.Used, Prying))
        {
            args.Handled = true;
            if (CrowbarSalvage(ent).Count == 0)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-mech-wreckage-nothing-pry", ("tool", args.Used)), null);
                return;
            }

            _tool.UseTool(args.Used, args.User, ent, 0, Prying, new VgMechSalvagePryDoAfterEvent());
        }
    }

    /// <summary>
    ///     vg13 mecha_wreckage/attackby(): a welder or wirecutters get one thing out 70% of the time, a crowbar always
    ///     pries one out; with nothing left the wreckage is gone.
    /// </summary>
    private void Salvage(Entity<VgMechWreckageComponent> ent, Content.Shared.DoAfter.DoAfterEvent args,
        ProtoId<Content.Shared.Tools.ToolQualityPrototype> quality)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        var user = args.User;
        var drop = Transform(user).Coordinates;
        if (quality == Prying)
        {
            var parts = CrowbarSalvage(ent);
            if (parts.Count == 0)
                return;
            var part = _random.Pick(parts);
            _transform.SetCoordinates(part, drop);
            _vgPopup.Visible(user, Loc.GetString("vg-mech-wreckage-pry-others", ("user", user), ("part", part), ("wreck", ent.Owner)),
                Loc.GetString("vg-mech-wreckage-pry-self", ("part", part), ("wreck", ent.Owner)), null);
        }
        else
        {
            var list = quality == Welding ? ent.Comp.WelderSalvage : ent.Comp.WirecuttersSalvage;
            if (list is not { Count: > 0 })
                return;

            if (!_random.Prob(0.7f))
            {
                _vgPopup.Self(user, Loc.GetString("vg-mech-wreckage-failed", ("wreck", ent.Owner)), null);
                return;
            }

            var type = _random.Pick(list);
            list.Remove(type);
            var part = Spawn(type, drop);
            _vgPopup.Visible(user, Loc.GetString("vg-mech-wreckage-cut-others", ("user", user), ("part", part), ("wreck", ent.Owner)),
                Loc.GetString("vg-mech-wreckage-cut-self", ("part", part), ("wreck", ent.Owner)), null);
        }

        if (ent.Comp.WelderSalvage is not { Count: > 0 } && ent.Comp.WirecuttersSalvage is not { Count: > 0 } &&
            CrowbarSalvage(ent).Count == 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-mech-wreckage-done", ("wreck", ent.Owner)), null);
            QueueDel(ent);
        }
    }

    #endregion

    private static AudioParams Volume(float gain)
    {
        return AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(gain));
    }
}
