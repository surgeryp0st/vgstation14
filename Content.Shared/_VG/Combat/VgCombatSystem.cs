using Content.Shared._VG.Genetics;
using Robust.Shared.Utility;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Input;
using Content.Shared._VG.Random;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 intents and zone selection. Everything is predicted: intent and zone changes come from shared key binds or
///     predictive events, and the click handling runs inside SS14's (predicted) interaction code.
/// </summary>
public sealed partial class VgCombatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private Content.Shared._VG.Popups.VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgShieldSystem _shield = default!;

    private static readonly SoundSpecifier MissSound = new SoundPathSpecifier("/Audio/Weapons/punchmiss.ogg");
    private static readonly SoundSpecifier ThudSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");
    private static readonly SoundSpecifier SlapSound = new SoundPathSpecifier("/Audio/_VG/Effects/slap1.ogg");

    private static readonly ProtoId<DamageTypePrototype> PunchDamageType = "Blunt";

    /// <summary>
    ///     vg13 human species max_hurt_damage: punches do 0-5, and 0 is a miss.
    /// </summary>
    private const int MaxPunchDamage = 5;

    /// <summary>
    ///     vg13 get_knockout_chance() base for humans.
    /// </summary>
    private const float KnockoutChance = 8;

    // vg13 apply_effect(x, WEAKEN), in Life() ticks.
    private const float PunchKnockdown = 2;
    private const float DisarmKnockdown = 4;

    // Salts for VgPredictedRandom, so different rolls in one tick don't share numbers.
    private const int SaltDisarm = 1;
    private const int SaltMelee = 2;

    private static readonly HashSet<string> ValidZones = new();

    public override void Initialize()
    {
        base.Initialize();

        foreach (var (_, zone) in VgKeyFunctions.Zones)
        {
            ValidZones.Add(zone);
        }

        SubscribeLocalEvent<VgIntentComponent, MapInitEvent>(OnMapInit, after: new[] { typeof(SharedCombatModeSystem) });
        SubscribeAllEvent<VgSetIntentEvent>(OnSetIntentEvent);
        SubscribeAllEvent<VgSetZoneEvent>(OnSetZoneEvent);
        SubscribeAllEvent<VgToggleAttackTypeEvent>((ev, args) => ToggleAttackType(args.SenderSession.AttachedEntity, ev.Type));
        SubscribeAllEvent<VgSetThrowModeEvent>((ev, args) => SetThrowMode(args.SenderSession.AttachedEntity, ev.On));

        var binds = CommandBinds.Builder;
        foreach (var (function, intent) in VgKeyFunctions.Intents)
        {
            binds.Bind(function, InputCmdHandler.FromDelegate(s => SetIntent(s?.AttachedEntity, intent), handle: false, outsidePrediction: false));
        }

        foreach (var (function, zone) in VgKeyFunctions.Zones)
        {
            binds.Bind(function, InputCmdHandler.FromDelegate(s => SetZone(s?.AttachedEntity, zone), handle: false, outsidePrediction: false));
        }

        binds.Bind(VgKeyFunctions.VgIntentCycle, InputCmdHandler.FromDelegate(CycleIntent, handle: false, outsidePrediction: false));
        // vg13 a-kick / a-bite: toggle the special attack.
        binds.Bind(VgKeyFunctions.VgKick, InputCmdHandler.FromDelegate(s => ToggleAttackType(s?.AttachedEntity, VgAttackType.Kick), handle: false, outsidePrediction: false));
        binds.Bind(VgKeyFunctions.VgBite, InputCmdHandler.FromDelegate(s => ToggleAttackType(s?.AttachedEntity, VgAttackType.Bite), handle: false, outsidePrediction: false));
        // vg13 toggle-throw-mode.
        binds.Bind(VgKeyFunctions.VgThrowMode, InputCmdHandler.FromDelegate(s => SetThrowMode(s?.AttachedEntity, null), handle: false, outsidePrediction: false));
        binds.Register<VgCombatSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        CommandBinds.Unregister<VgCombatSystem>();
    }

    private void OnMapInit(Entity<VgIntentComponent> ent, ref MapInitEvent args)
    {
        // Intents replace combat mode: no toggle, and it stays off so it never blocks interactions.
        if (!TryComp<CombatModeComponent>(ent, out var combat))
            return;

        _actions.RemoveAction(ent.Owner, combat.CombatToggleActionEntity);
        _combatMode.SetInCombatMode(ent, false, combat);
    }

    private void OnSetIntentEvent(VgSetIntentEvent ev, EntitySessionEventArgs args)
    {
        SetIntent(args.SenderSession.AttachedEntity, ev.Intent);
    }

    private void OnSetZoneEvent(VgSetZoneEvent ev, EntitySessionEventArgs args)
    {
        SetZone(args.SenderSession.AttachedEntity, ev.Zone);
    }

    private void CycleIntent(ICommonSession? session)
    {
        if (TryComp<VgIntentComponent>(session?.AttachedEntity, out var comp))
            SetIntent(session.AttachedEntity, (VgIntent) (((int) comp.Intent + 1) % 4));
    }

    public void SetIntent(EntityUid? uid, VgIntent intent)
    {
        if (!TryComp<VgIntentComponent>(uid, out var comp) || comp.Intent == intent || !Enum.IsDefined(intent))
            return;

        comp.Intent = intent;
        Dirty(uid.Value, comp);
    }

    public void SetZone(EntityUid? uid, string zone)
    {
        if (!TryComp<VgIntentComponent>(uid, out var comp) || comp.Zone == zone || !ValidZones.Contains(zone))
            return;

        comp.Zone = zone;
        Dirty(uid.Value, comp);
    }

    /// <summary>
    ///     Whether this mob attacks through vg13 intents rather than SS14 combat mode.
    /// </summary>
    public bool UsesIntents(EntityUid uid)
    {
        return HasComp<VgIntentComponent>(uid);
    }

    public VgIntent? GetIntent(EntityUid uid)
    {
        return TryComp<VgIntentComponent>(uid, out var comp) ? comp.Intent : null;
    }

    /// <summary>
    ///     The zone this mob is aiming at; the chest for mobs without a zone selector.
    /// </summary>
    public string GetZone(EntityUid uid)
    {
        return TryComp<VgIntentComponent>(uid, out var comp) ? comp.Zone : VgLimbs.Chest;
    }

    /// <summary>
    ///     vg13 gun afterattack()/attack(): a gun fires at anything out of reach whatever the intent. Clicking something in
    ///     reach is an interaction instead, or a pistol whip, unless the gun has a shot and the mob is shot point blank
    ///     (<see cref="ShootsPointBlank"/>).
    /// </summary>
    public bool ShouldFireGun(EntityUid user, EntityUid gun, EntityCoordinates coordinates, EntityUid? target)
    {
        if (target is { } clicked && clicked != user && _interaction.InRangeUnobstructed(user, clicked))
            return ShootsPointBlank(user, gun, clicked);

        return target != user && !_interaction.InRangeUnobstructed(user, coordinates);
    }

    /// <summary>
    ///     vg13 gun attack(): a loaded gun clicked on an adjacent mob shoots it point blank on harm intent (unless the user
    ///     is pacified), or if it's one of the gun's gun-mode targets. Otherwise the gun is a club.
    /// </summary>
    public bool ShootsPointBlank(EntityUid user, EntityUid gun, EntityUid target)
    {
        if (!HasComp<GunComponent>(gun) || !HasComp<MobStateComponent>(target) || !CanDischarge(gun))
            return false;

        if (TryComp<VgGunComponent>(gun, out var vgGun) && vgGun.Targets.Contains(target))
            return true;

        return GetIntent(user) == VgIntent.Harm && !HasComp<PacifiedComponent>(user);
    }

    /// <summary>
    ///     vg13 point_blank: the shooter is right next to who they shot.
    /// </summary>
    public bool PointBlank(EntityUid shooter, EntityUid target)
    {
        // The shooter may be gone by the time the shot lands.
        return shooter != target && Exists(shooter) && _interaction.InRangeUnobstructed(shooter, target);
    }

    /// <summary>
    ///     vg13 can_discharge(): the gun has something to fire.
    /// </summary>
    public bool CanDischarge(EntityUid gun)
    {
        var ev = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref ev);
        return ev.Count > 0;
    }

    /// <summary>
    ///     vg13 ClickOn(): while the attack delay runs, clicks do nothing.
    /// </summary>
    public bool AttackDelayed(EntityUid user)
    {
        return TryComp<VgIntentComponent>(user, out var comp) && comp.NextAttack > _timing.CurTime;
    }

    /// <summary>
    ///     vg13 delayNextAttack(): no clicks for this long from now.
    /// </summary>
    public void DelayNextAttack(EntityUid user, TimeSpan delay)
    {
        if (!TryComp<VgIntentComponent>(user, out var comp))
            return;

        comp.NextAttack = _timing.CurTime + delay;
        Dirty(user, comp);
    }

    /// <summary>
    ///     vg13 ClickOn(): clicking a mob next to you, yourself included, with an item or without, starts the attack
    ///     delay.
    /// </summary>
    public void ClickedMob(EntityUid user, EntityUid target)
    {
        if (!HasComp<MobStateComponent>(target) || !TryComp<VgIntentComponent>(user, out var comp))
            return;

        comp.NextAttack = _timing.CurTime + comp.AttackDelay;
        Dirty(user, comp);
    }

    /// <summary>
    ///     vg13 attack_hand() on a mob: what an empty-handed click does, by intent. Returns false to let SS14's normal
    ///     hand interaction run (help intent, or anything that isn't a mob).
    /// </summary>
    public bool TryUnarmed(EntityUid user, EntityUid target)
    {
        if (!TryComp<VgIntentComponent>(user, out var comp) || target == user)
            return false;

        // vg13 kick_act() on things: the server's alone (the client has nothing of it to predict). A hulk's empty hand
        // smashes walls, windows and tables first (vg13 attack_hand() on them).
        if (!HasComp<MobStateComponent>(target))
        {
            if (_net.IsClient)
                return false;

            if (VgMutations.Has(EntityManager, user, VgMutations.Hulk))
            {
                var smash = new VgHulkSmashEvent(target);
                RaiseLocalEvent(user, ref smash);
                if (smash.Handled)
                    return true;
            }

            return TryKickObject(user, target, comp);
        }

        // Combat is the server's (nothing of it is predicted): the attacking client only says whether the click is
        // ours, so SS14's hand interaction doesn't run in its place.
        if (_net.IsClient)
        {
            switch (comp.Intent)
            {
                case VgIntent.Harm:
                case VgIntent.Disarm:
                case VgIntent.Grab:
                    return true;
                default:
                    return _standing.IsDown(target) && !_mobState.IsIncapacitated(target) && HasComp<VgStatusComponent>(target);
            }
        }

        // vg13 share_contact_diseases(): whatever the intent, a hand touches the zone aimed at.
        var contact = new Content.Shared._VG.Disease.VgContactEvent(target, Content.Shared._VG.Body.VgBodyParts.Hands, VgLimbs.PartOf(comp.Zone));
        RaiseLocalEvent(user, ref contact);

        // vg13 handleSpecialAttack(): a toggled kick or bite on harm intent.
        if (TrySpecialAttack(user, target, comp))
            return true;

        // vg13 /mob/living/carbon/human/attack_hand(): (M != src) && check_shields(0, M), whatever the intent.
        if (HasComp<VgBodyComponent>(target) && _shield.CheckShields(target, 0, user))
        {
            Visible(user, target, Loc.GetString("vg-shield-touch",
                ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(target, EntityManager))));
            return true;
        }

        switch (comp.Intent)
        {
            case VgIntent.Disarm:
                Disarm(user, target, comp);
                return true;
            case VgIntent.Grab:
                var hand = new Content.Shared._VG.Farm.VgGrabIntentHandEvent(user);
                RaiseLocalEvent(target, ref hand);
                if (!hand.Handled)
                    _grab.TryGrab(user, target);
                return true;
            case VgIntent.Harm:
                if (_melee.TryGetWeapon(user, out var weaponUid, out var weapon))
                    _melee.AttemptLightAttack(user, weaponUid, weapon, target);
                return true;
            default:
                // vg13 help_shake_act(): someone lying down (and not in crit) gets shaken awake; the rest is SS14's.
                if (!_standing.IsDown(target) || _mobState.IsIncapacitated(target) || !HasComp<VgStatusComponent>(target))
                    return false;

                _status.Shake(target);
                _audio.PlayPvs(ThudSound, target);
                Visible(user, target, Loc.GetString("vg-shake-awake",
                    ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(target, EntityManager))));
                return true;
        }
    }

    /// <summary>
    ///     vg13 do_attack_animation(): everyone who can see it is told to draw the attack. Server only.
    /// </summary>
    public void AttackAnimation(EntityUid attacker, EntityUid target, EntityUid tool)
    {
        if (!_net.IsServer || attacker == target)
            return;

        // vg13 get_dir(src, target), from where the server has them (the client may be mid-glide).
        var xforms = EntityManager.System<SharedTransformSystem>();
        var offset = xforms.GetWorldPosition(target) - xforms.GetWorldPosition(attacker);
        var direction = new System.Numerics.Vector2(Step(offset.X), Step(offset.Y));

        RaiseNetworkEvent(new VgAttackAnimationEvent(GetNetEntity(attacker), GetNetEntity(target), GetNetEntity(tool), direction),
            Robust.Shared.Player.Filter.Pvs(target, entityManager: EntityManager));
    }

    private static float Step(float axis)
    {
        return axis > 0.01f ? 1 : axis < -0.01f ? -1 : 0;
    }

    /// <summary>
    ///     vg13 attack(): on harm intent, an item that does damage hits the mob it's clicked on, before any other use it
    ///     has on mobs (SS14 lights people with hot items, sprays them with extinguishers, mops them...). Guns keep their
    ///     own rules (point blank, or pistol whipping when empty).
    /// </summary>
    /// <summary>vg13 <c>zone_sel.selecting == "eyes" || LIMB_HEAD</c>.</summary>
    public bool AimsAtEyes(EntityUid user)
    {
        return TryComp<VgIntentComponent>(user, out var comp) &&
            comp.Zone is Content.Shared._VG.Body.VgLimbs.Eyes or Content.Shared._VG.Body.VgLimbs.Head;
    }

    public bool HitsFirst(EntityUid user, EntityUid used, EntityUid target)
    {
        if (GetIntent(user) != VgIntent.Harm || target == user || !HasComp<MobStateComponent>(target) ||
            HasComp<GunComponent>(used) || !TryComp<MeleeWeaponComponent>(used, out var weapon))
        {
            return false;
        }

        // vg13 syringe attack() does nothing; its afterattack() stabs (VgSyringeSystem).
        if (HasComp<Content.Shared._VG.Chemistry.VgSyringeComponent>(used))
            return false;

        // vg13 utensil attack(): a loaded spoon or fork feeds them instead, and an empty fork at the eyes stabs one.
        if (TryComp<Content.Shared._VG.Kitchen.VgUtensilComponent>(used, out var utensil) &&
            (utensil.Loaded != null || utensil.Eyestab && AimsAtEyes(user)))
        {
            return false;
        }

        return _melee.GetDamage(used, user, weapon).GetTotal() > 0;
    }

    /// <summary>
    ///     vg13 attackby(): an item that nothing else reacted to hits whatever was clicked. Mobs always get hit, as in
    ///     vg13; anything else only on harm intent, so stray clicks don't smash things.
    /// </summary>
    public void ItemFallback(EntityUid user, EntityUid used, EntityUid target)
    {
        if (!TryComp<VgIntentComponent>(user, out var comp) || target == used)
            return;

        var isMob = HasComp<MobStateComponent>(target);
        if (!isMob && (comp.Intent != VgIntent.Harm || !HasComp<DamageableComponent>(target)))
            return;

        // A loaded gun on harm intent shoots an adjacent mob point blank instead of clubbing it (vg13 pistol whipping
        // is everything else).
        if (isMob && ShootsPointBlank(user, used, target))
            return;

        if (!_melee.TryGetWeapon(user, out var weaponUid, out var weapon) || weaponUid != used)
            return;

        // Combat is the server's.
        if (_net.IsClient)
            return;

        // vg13 obj/item on_attack(): the attack animation, hit or miss, and delayNextAttack(attack_delay), also when
        // the thing hit is an object (a window, a machine).
        if (_melee.AttemptLightAttack(user, weaponUid, weapon, target))
            AttackAnimation(user, target, used);
        DelayNextAttack(user, comp.AttackDelay);
    }

    /// <summary>
    ///     Called by SS14 melee just before a light attack lands. Aims it at the attacker's selected zone, with vg13's
    ///     miss chances, and swaps unarmed damage for a vg13 punch. Returns false if the attack missed.
    /// </summary>
    public bool TryAimMelee(EntityUid user, EntityUid target, EntityUid weapon, ref DamageSpecifier damage)
    {
        // vg13 /mob/living/carbon/attack_animal(): check_shields(0, M) before an animal's attack lands.
        if (!HasComp<VgIntentComponent>(user) && user != target && HasComp<MobStateComponent>(target) && _shield.CheckShields(target, 0, user))
            return false;

        if (!TryComp<VgIntentComponent>(user, out var comp) || !HasComp<MobStateComponent>(target))
            return true;

        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, GetNetEntity(target).Id, SaltMelee);

        if (weapon == user)
            return Punch(user, target, comp, random, ref damage);

        // vg13 carbon/attacked_by() for carbons that aren't human: no zones, but shields all the same.
        if (!TryComp<VgBodyComponent>(target, out var body))
            return user == target || !_shield.CheckShields(target, damage.GetTotal().Float(), weapon);

        // vg13 carbon/attacked_by(). You can't miss yourself.
        var zone = target == user ? VgLimbs.CheckZone(comp.Zone) : ZoneWithMissChance(comp.Zone, target, random);
        var missingLimb = false;
        if (zone != null && body.Limbs.TryGetValue(zone, out var aimed) && !aimed.IsExisting)
        {
            missingLimb = true;
            zone = null;
        }

        if (zone == null)
        {
            // Someone who's down can't dodge; vg13 then lands the hit on the chest.
            if (_mobState.IsAlive(target))
            {
                var key = missingLimb ? "vg-attack-miss-missing-limb" : "vg-attack-miss-item";
                var limbName = missingLimb && body.Limbs.TryGetValue(VgLimbs.CheckZone(comp.Zone), out var missing)
                    ? Loc.GetString(missing.Name)
                    : string.Empty;
                Visible(user, target, Loc.GetString(key,
                    ("user", Identity.Entity(user, EntityManager)),
                    ("target", Identity.Entity(target, EntityManager)),
                    ("item", weapon),
                    ("limb", limbName)));
                _audio.PlayPvs(MissSound, target);
                return false;
            }

            zone = VgLimbs.Chest;
        }

        damage = damage.WithVgAttack(VgArmorType.Melee, zone);

        // vg13 attacked_by(): a hulk hits twice as hard with anything.
        if (VgMutations.Has(EntityManager, user, VgMutations.Hulk))
            damage *= 2;

        // vg13 attacked_by(): (user != src) && check_shields(power, I).
        if (user != target && _shield.CheckShields(target, damage.GetTotal().Float(), weapon))
            return false;

        if (body.Limbs.TryGetValue(zone, out var limb))
        {
            Visible(user, target, Loc.GetString("vg-attack-hit-item",
                ("user", Identity.Entity(user, EntityManager)),
                ("target", Identity.Entity(target, EntityManager)),
                ("item", weapon),
                ("limb", Loc.GetString(limb.Name))));
        }

        return true;
    }

    /// <summary>
    ///     vg13 unarmed_attack_mob() for humans: 0-5 brute at roughly the aimed zone, with a chance to knock down.
    /// </summary>
    private bool Punch(EntityUid user, EntityUid target, VgIntentComponent comp, System.Random random, ref DamageSpecifier damage)
    {
        var userIdentity = Identity.Entity(user, EntityManager);
        var targetIdentity = Identity.Entity(target, EntityManager);

        // vg13 get_unarmed_damage(): rand(0, max_hurt_damage) from the species, plus its punch damage and claws.
        var species = _species.Get(user);
        var amount = random.Next(0, (species?.MaxHurtDamage ?? MaxPunchDamage) + 1);
        if (amount == 0)
        {
            Visible(user, target, Loc.GetString("vg-attack-miss-unarmed", ("user", userIdentity), ("target", targetIdentity)));
            _audio.PlayPvs(MissSound, target);
            return false;
        }

        AttackAnimation(user, target, user);

        // vg13: the species' punch damage and claws are added to a hit, not to a miss; a hulk adds 5 and knocks out
        // more often (get_unarmed_damage(), get_knockout_chance()).
        var hulk = VgMutations.Has(EntityManager, user, VgMutations.Hulk);
        if (hulk)
            amount += 5;

        var sharpness = species?.PunchSharpness ?? 0;
        if (species != null)
        {
            amount += species.PunchDamage;
            if (species.Claws)
            {
                amount += 3;
                sharpness = MathF.Max(sharpness, 1.5f);
            }
        }

        // vg13 unarmed attacks check melee armor, absorb included.
        damage = new DamageSpecifier(_proto.Index(PunchDamageType), amount)
            .WithVgAttack(VgArmorType.Melee, HasComp<VgBodyComponent>(target) ? _body.RandomZone(target, comp.Zone) : null, absorb: true);

        damage.VgSharpness = sharpness;
        var verb = Loc.GetString(species?.AttackVerb ?? "vg-attack-verb-punches");
        Visible(user, target, Loc.GetString("vg-attack-punch", ("user", userIdentity), ("target", targetIdentity), ("verb", verb)));

        if (random.Prob(KnockoutChance + (hulk ? 12 : 0)))
        {
            Visible(user, target, Loc.GetString("vg-attack-knockdown", ("user", userIdentity), ("target", targetIdentity)));
            _status.Knockdown(target, PunchKnockdown);
        }

        return true;
    }

    /// <summary>
    ///     vg13 human disarm_mob(): slap the face, or 40% miss, 40% push over, otherwise break their pulls or knock the
    ///     item out of their hand.
    /// </summary>
    private void Disarm(EntityUid user, EntityUid target, VgIntentComponent comp)
    {
        if (!_blocker.CanAttack(user, target, disarm: true))
            return;

        var userIdentity = Identity.Entity(user, EntityManager);
        var targetIdentity = Identity.Entity(target, EntityManager);
        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, GetNetEntity(target).Id, SaltDisarm);

        if (comp.Zone == VgLimbs.Head &&
            TryComp<VgBodyComponent>(target, out var body) &&
            body.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting)
        {
            Visible(user, target, Loc.GetString("vg-disarm-slap", ("user", userIdentity), ("target", targetIdentity)));
            _audio.PlayPvs(SlapSound, target);
            return;
        }

        if (random.Prob(40))
        {
            Visible(user, target, Loc.GetString("vg-disarm-miss", ("user", userIdentity), ("target", targetIdentity)));
            _audio.PlayPvs(MissSound, target);
            return;
        }

        AttackAnimation(user, target, user);

        _audio.PlayPvs(ThudSound, target);

        if (random.Prob(40))
        {
            Visible(user, target, Loc.GetString("vg-disarm-push", ("user", userIdentity), ("target", targetIdentity)));
            _status.Knockdown(target, DisarmKnockdown);
            return;
        }

        // Disarming breaks what they're pulling; only if there was nothing to break do they drop their item.
        if (TryComp<PullerComponent>(target, out var puller) &&
            puller.Pulling is { } pulled &&
            TryComp<PullableComponent>(pulled, out var pullable) &&
            _pulling.TryStopPull(pulled, pullable, user))
        {
            Visible(user, target, Loc.GetString("vg-disarm-break-pull",
                ("user", userIdentity),
                ("target", targetIdentity),
                ("pulled", Identity.Entity(pulled, EntityManager))));
            return;
        }

        _hands.TryDrop(target, checkActionBlocker: false);
        Visible(user, target, Loc.GetString("vg-disarm-success", ("user", userIdentity), ("target", targetIdentity)));
    }

    /// <summary>
    ///     vg13 get_zone_with_miss_chance(): returns the zone hit, or null for a clean miss. People lying down or buckled
    ///     can't dodge.
    /// </summary>
    /// <param name="modifier">vg13 miss_chance_mod: added to the zone's miss chance (projectiles use -30).</param>
    public string? ZoneWithMissChance(string zone, EntityUid target, System.Random random, float modifier = 0)
    {
        zone = VgLimbs.CheckZone(zone);
        if (_standing.IsDown(target) || _buckle.IsBuckled(target))
            return zone;

        var missChance = zone switch
        {
            VgLimbs.Head => 40,
            VgLimbs.LeftLeg or VgLimbs.RightLeg or VgLimbs.LeftArm or VgLimbs.RightArm => 20,
            VgLimbs.LeftHand or VgLimbs.RightHand or VgLimbs.LeftFoot or VgLimbs.RightFoot => 50,
            _ => 10,
        };

        if (!random.Prob(MathF.Max(0, missChance + modifier)))
            return zone;

        if (random.Prob(70))
            return null;

        return random.Next(1, 11) switch
        {
            1 => VgLimbs.Head,
            2 => VgLimbs.LeftArm,
            3 => VgLimbs.RightArm,
            4 => VgLimbs.Chest,
            5 => VgLimbs.LeftFoot,
            6 => VgLimbs.RightFoot,
            7 => VgLimbs.LeftHand,
            8 => VgLimbs.RightHand,
            9 => VgLimbs.LeftLeg,
            _ => VgLimbs.RightLeg,
        };
    }

    /// <summary>
    ///     vg13 visible_message() for an attack the attacker's client predicts: they see it right away, and the server
    ///     shows it to everyone else.
    /// </summary>
    /// <summary>
    ///     vg13 visible_message(): the attack line for everyone who sees it, the attacker and target included, in chat
    ///     and as a popup.
    /// </summary>
    private void Visible(EntityUid user, EntityUid target, string message)
    {
        // Nobody predicted it (combat is server-only), so the attacker gets the message from the server too.
        _vgPopup.Visible(target, message, message, null);
    }
}
