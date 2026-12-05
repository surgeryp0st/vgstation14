using Content.Shared.Stunnable;
using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Genetics;

/// <summary>
///     vg13's genetic spells (goon_powers.dm, goon_disabilities.dm, vg_powers.dm) as SS14 actions, granted by their
///     genes while active. Server only, like the rest of vg13's combat.
/// </summary>
public sealed partial class VgGenePowersSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgGeneticsSystem _genetics = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgTileMovementSystem _tiles = default!;

    private static readonly SoundSpecifier Bamf = new SoundPathSpecifier("/Audio/_VG/Effects/bamf.ogg");
    private static readonly SoundSpecifier EatFood = new SoundPathSpecifier("/Audio/_VG/Items/eatfood.ogg");
    private static readonly SoundSpecifier ThudSwoosh = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
    private static readonly SoundSpecifier Bang = new SoundPathSpecifier("/Audio/_VG/Effects/bang.ogg");

    /// <summary>vg13 T0C.</summary>
    private const float T0C = 273.15f;

    /// <summary>vg13 leap duration 1 SECONDS: ten steps, one a decisecond.</summary>
    private const int LeapSteps = 10;
    private static readonly TimeSpan LeapStep = TimeSpan.FromSeconds(0.1);

    /// <summary>vg13 EAT_MOB_DELAY.</summary>
    private static readonly TimeSpan EatMobDelay = TimeSpan.FromSeconds(30);

    /// <summary>vg13 /spell/targeted/eat valid_targets: the animals it can eat whole (and any item).</summary>
    private static readonly HashSet<string> EdibleMobs = new()
    {
        "MobParrot", "MobCat", "MobCorgi", "MobCrab", "MobMouse", "MobMonkey", "MobAdultSlimes", "MobTomatoKiller",
        "MobLizard", "MobCow", "VgMobChicken", "VgMobChick", "MobChicken",
    };

    private static readonly string[] RandomThoughts =
    {
        "what to have for lunch", "the future", "the past", "money", "their hair", "what to do next", "their job",
        "space", "amusing things", "sad things", "annoying things", "happy things", "something incoherent",
        "something they did wrong", "getting those valids", "burning catpeople", "something spooky", "something lewd",
        "odd things", "dumb things", "lighting things on fire", "lighting themselves on fire", "blowing things up",
        "blowing themeselves up", "shooting everyone", "shooting themselves",
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgDnaComponent, VgImmolateActionEvent>(OnImmolate);
        SubscribeLocalEvent<VgDnaComponent, VgCryokinesisActionEvent>(OnCryokinesis);
        SubscribeLocalEvent<VgDnaComponent, VgEatActionEvent>(OnEat);
        SubscribeLocalEvent<VgDnaComponent, VgEatLimbDoAfterEvent>(OnEatLimb);
        SubscribeLocalEvent<VgDnaComponent, VgLeapActionEvent>(OnLeap);
        SubscribeLocalEvent<VgDnaComponent, VgEmpathActionEvent>(OnEmpath);
        SubscribeLocalEvent<VgDnaComponent, VgFarsightActionEvent>(OnFarsight);
        InitializeShapes();
    }

    #region Immolate

    /// <summary>vg13 immolate cast(): half a fire stack, and alight.</summary>
    private void OnImmolate(Entity<VgDnaComponent> ent, ref VgImmolateActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _audio.PlayPvs(Bamf, ent);
        _flammable.AdjustFireStacks(ent, 0.5f);
        _flammable.Ignite(ent, ent);
        _popup.Visible(ent, Loc.GetString("vg-gene-power-immolate", ("target", ent.Owner)), null, null);
    }

    #endregion

    #region Cryokinesis

    /// <summary>vg13 cryokinesis cast(): body temperature down 5 (to no lower than 29 C), 10 burn, put out.</summary>
    private void OnCryokinesis(Entity<VgDnaComponent> ent, ref VgCryokinesisActionEvent args)
    {
        if (args.Handled || !HasComp<VgBodyComponent>(args.Target))
            return;

        args.Handled = true;
        var target = args.Target;
        if (VgMutations.Has(EntityManager, target, VgMutations.ResistCold))
        {
            _popup.Visible(target, Loc.GetString("vg-gene-power-cryo-resisted", ("target", target)), null, null);
            return;
        }

        if (TryComp<TemperatureComponent>(target, out var temperature))
            _temperature.VgSetTemperature((target, temperature), MathF.Max(T0C + 29, temperature.Temperature - 5));

        _damageable.TryChangeDamage(target, new DamageSpecifier(_prototypes.Index<DamageTypePrototype>("Burn"), 10), true,
            origin: ent);
        _flammable.Extinguish(target);
        _popup.Visible(target, Loc.GetString("vg-gene-power-cryo", ("target", target)), null, null);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):user} used cryokinesis on {ToPrettyString(target):target}");
    }

    #endregion

    #region Matter eater

    /// <summary>vg13 eat cast(): an item or a small animal next to you goes down in one; a person's limb takes 30 s.</summary>
    private void OnEat(Entity<VgDnaComponent> ent, ref VgEatActionEvent args)
    {
        if (args.Handled)
            return;

        var target = args.Target;
        if (target == ent.Owner || _container.IsEntityInContainer(target) && !HasComp<ItemComponent>(target))
            return;

        if (TryComp<VgBodyComponent>(target, out var body) && HasComp<VgIntentComponent>(target))
        {
            args.Handled = true;
            StartEatingLimb(ent, (target, body));
            return;
        }

        if (!HasComp<ItemComponent>(target) && !IsEdibleMob(target))
            return;

        args.Handled = true;
        _popup.Visible(ent, Loc.GetString("vg-gene-power-eat", ("user", ent.Owner), ("target", target)), null, null);
        _audio.PlayPvs(EatFood, ent);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):user} ate {ToPrettyString(target):target}");
        QueueDel(target);
        Heal(ent);
    }

    private bool IsEdibleMob(EntityUid uid)
    {
        if (!HasComp<MobStateComponent>(uid) || MetaData(uid).EntityPrototype is not { } proto)
            return false;

        if (EdibleMobs.Contains(proto.ID))
            return true;

        return _prototypes.EnumerateAllParents<EntityPrototype>(proto.ID).Any(p => EdibleMobs.Contains(p.id));
    }

    private void StartEatingLimb(Entity<VgDnaComponent> ent, Entity<VgBodyComponent> target)
    {
        var zone = CompOrNull<VgIntentComponent>(ent)?.Zone ?? VgLimbs.Chest;
        if (zone is "mouth" or "eyes")
            zone = VgLimbs.Head;

        if (!target.Comp.Limbs.TryGetValue(zone, out var limb) || !limb.IsExisting)
        {
            _popup.Self(ent, Loc.GetString("vg-gene-power-eat-no-limb"), null);
            return;
        }

        var limbName = Loc.GetString(limb.Name);
        var refusal = zone switch
        {
            VgLimbs.Head => "vg-gene-power-eat-head",
            VgLimbs.Chest => "vg-gene-power-eat-chest",
            VgLimbs.Groin => "vg-gene-power-eat-groin",
            _ => null,
        };

        if (refusal != null)
        {
            _popup.Self(ent, Loc.GetString(refusal, ("target", target.Owner), ("limb", limbName)), null);
            return;
        }

        _popup.Visible(ent, Loc.GetString("vg-gene-power-eat-limb-start", ("user", ent.Owner), ("target", target.Owner), ("limb", limbName)), null, null);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, EatMobDelay, new VgEatLimbDoAfterEvent(zone), ent, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
        });
    }

    private void OnEatLimb(Entity<VgDnaComponent> ent, ref VgEatLimbDoAfterEvent args)
    {
        if (args.Handled || args.Target is not { } target || !TryComp<VgBodyComponent>(target, out var body))
            return;

        args.Handled = true;
        if (!body.Limbs.TryGetValue(args.Limb, out var limb) || !limb.IsExisting)
            return;

        var limbName = Loc.GetString(limb.Name);
        if (args.Cancelled)
        {
            _popup.Self(ent, Loc.GetString("vg-gene-power-eat-limb-interrupted", ("target", target), ("limb", limbName)), null);
            return;
        }

        _popup.Visible(ent,
            Loc.GetString("vg-gene-power-eat-limb-others", ("user", ent.Owner), ("target", target), ("limb", limbName)),
            Loc.GetString("vg-gene-power-eat-limb-self", ("target", target), ("limb", limbName)),
            null);
        _audio.PlayPvs(EatFood, ent);
        _adminLog.Add(LogType.Action, LogImpact.High, $"{ToPrettyString(ent):user} ate {ToPrettyString(target):target}'s {args.Limb}");
        _body.DropLimb((target, body), limb, force: true, spawnLimb: false);
        Heal(ent);
    }

    /// <summary>vg13 doHeal(): 4 brute off each limb.</summary>
    private void Heal(EntityUid uid)
    {
        if (!TryComp<VgBodyComponent>(uid, out var body))
            return;

        var limbs = body.Limbs.Values.Count(l => l.IsExisting);
        _damageable.TryChangeDamage(uid, new DamageSpecifier(_prototypes.Index<DamageTypePrototype>("Brute"), -4 * limbs), true,
            interruptsDoAfters: false);
    }

    #endregion

    #region Leap

    /// <summary>vg13 leap cast(): ten steps the way you face; inside something, you hit your head on it.</summary>
    private void OnLeap(Entity<VgDnaComponent> ent, ref VgLeapActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (_container.TryGetContainingContainer((ent.Owner, null, null), out var container))
        {
            _popup.Self(ent, Loc.GetString("vg-gene-power-leap-container", ("container", container.Owner)), null);
            _status.Paralyse(ent, 3);
            _status.Knockdown(ent, 5);
            _popup.Visible(container.Owner, Loc.GetString("vg-gene-power-leap-container-others", ("container", container.Owner)), null, null);
            _audio.PlayPvs(Bang, container.Owner);
            return;
        }

        if (HasComp<KnockedDownComponent>(ent) || HasComp<StunnedComponent>(ent) || HasComp<VgLeapingComponent>(ent))
        {
            _popup.Self(ent, Loc.GetString("vg-gene-power-leap-cant"), null);
            return;
        }

        _popup.Visible(ent, Loc.GetString("vg-gene-power-leap", ("user", ent.Owner)), null, null);
        _audio.PlayPvs(ThudSwoosh, ent);

        var leap = EnsureComp<VgLeapingComponent>(ent);
        leap.Direction = Transform(ent).LocalRotation.GetCardinalDir();
        leap.StepsLeft = LeapSteps;
        leap.NextStep = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgLeapingComponent>();
        while (query.MoveNext(out var uid, out var leap))
        {
            if (leap.NextStep > now)
                continue;

            if (leap.StepsLeft <= 0)
            {
                RemCompDeferred<VgLeapingComponent>(uid);
                Land(uid);
                continue;
            }

            leap.StepsLeft--;
            leap.NextStep = now + LeapStep;
            _tiles.Step(uid, leap.Direction, LeapStep);
        }

        UpdateCharges(now);
    }

    /// <summary>vg13: the fat crash down two times in three.</summary>
    private void Land(EntityUid uid)
    {
        if (TryComp<VgNutritionComponent>(uid, out var nutrition) && nutrition.Fat && _random.Prob(0.66f))
        {
            _popup.Visible(uid, Loc.GetString("vg-gene-power-leap-crash", ("user", uid)), null, null);
            _status.Knockdown(uid, 10);
            _status.Stun(uid, 5);
        }
    }

    #endregion

    #region Empath

    /// <summary>vg13 empath cast(): someone's condition, mood and thoughts.</summary>
    private void OnEmpath(Entity<VgDnaComponent> ent, ref VgEmpathActionEvent args)
    {
        if (args.Handled || !HasComp<VgBodyComponent>(args.Target))
            return;

        args.Handled = true;
        var target = args.Target;
        string Say(string id, params (string, object)[] extra) => Loc.GetString(id, extra.Prepend(("target", (object) target)).ToArray());

        if (VgMutations.Has(EntityManager, target, VgMutations.PsyResist))
        {
            _popup.Self(ent, $"<span class='warning'>{Say("vg-gene-power-empath-resisted")}</span>", null);
            return;
        }

        if (_mobState.IsDead(target))
        {
            _popup.Self(ent, $"<span class='warning'>{Say("vg-gene-power-empath-dead")}</span>", null);
            return;
        }

        var health = 100 - _damageable.GetTotalDamage(target).Float();
        if (health < 0)
        {
            _popup.Self(ent, $"<span class='warning'>{Say("vg-gene-power-empath-dying")}</span>", null);
            return;
        }

        var thoughts = Loc.GetString("vg-gene-power-empath-thinking", ("thing", _random.Pick(RandomThoughts)));
        var pain = health;
        if (TryComp<FlammableComponent>(target, out var flammable) && flammable.FireStacks > 0)
        {
            pain -= 50;
            thoughts = Loc.GetString("vg-gene-power-empath-fire");
        }

        var condition = pain switch
        {
            >= 81 => "good",
            >= 61 => "mild",
            >= 41 => "significant",
            >= 21 => "severe",
            _ => "excruciating",
        };

        if (condition == "excruciating")
            thoughts = Loc.GetString("vg-gene-power-empath-mortality");

        var intent = CompOrNull<VgIntentComponent>(target)?.Intent;
        var mood = intent switch
        {
            VgIntent.Help => "benevolent",
            VgIntent.Disarm => "cautious",
            VgIntent.Grab => "hostile",
            VgIntent.Harm => "cruel",
            _ => "strange",
        };

        if (intent == VgIntent.Harm)
        {
            foreach (var other in _lookupMobsNear(target))
            {
                thoughts = Loc.GetString("vg-gene-power-empath-punching", ("other", other));
                break;
            }
        }

        var lines = new[]
        {
            $"<span class='notice'><b>{Say("vg-gene-power-empath-header")}</b></span>",
            $"<span class='notice'> {Say($"vg-gene-power-empath-condition-{condition}")}</span>",
            $"<span class='notice'> {Say($"vg-gene-power-empath-mood-{mood}")}</span>",
            $"<span class='notice'> {Say("vg-gene-power-empath-thoughts", ("thoughts", thoughts))}</span>",
        };
        _popup.Self(ent, string.Join("<br>", lines), null);

        if (_genetics.HasGene(target, "VgGeneEmpath"))
            _popup.Self(target, $"<span class='warning'>{Loc.GetString("vg-gene-power-empath-sensed", ("user", ent.Owner))}</span>", null);
        else if (_random.Prob(0.05f))
            _popup.Self(target, $"<span class='warning'>{Loc.GetString("vg-gene-power-empath-intrusion")}</span>", null);
    }

    private IEnumerable<EntityUid> _lookupMobsNear(EntityUid target)
    {
        foreach (var other in _lookup.GetEntitiesInRange<MobStateComponent>(Transform(target).Coordinates, 7))
        {
            if (other.Owner != target)
                yield return other.Owner;
        }
    }

    [Dependency] private EntityLookupSystem _lookup = default!;

    #endregion

    #region Farsight

    /// <summary>vg13 farsight: the view two tiles wider (world.view 7 + 2), toggled.</summary>
    private void OnFarsight(Entity<VgDnaComponent> ent, ref VgFarsightActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Farsight = !ent.Comp.Farsight;
        SetFarsight(ent, ent.Comp.Farsight);
        _popup.Self(ent, Loc.GetString(ent.Comp.Farsight ? "vg-gene-power-farsight-on" : "vg-gene-power-farsight-off"), null);
    }

    /// <summary>15 tiles across become 19.</summary>
    public void SetFarsight(EntityUid uid, bool on)
    {
        var zoom = on ? new Vector2(19f / 15f) : Vector2.One;
        _contentEye.SetMaxZoom(uid, Vector2.Max(zoom, Vector2.One));
        _contentEye.SetZoom(uid, zoom, ignoreLimits: true);
    }

    #endregion
}

/// <summary>A vg13 genetic leap in progress.</summary>
[RegisterComponent]
public sealed partial class VgLeapingComponent : Component
{
    [DataField]
    public Direction Direction;

    [DataField]
    public int StepsLeft;

    [DataField]
    public TimeSpan NextStep;
}
