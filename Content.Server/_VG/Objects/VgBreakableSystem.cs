using System.Numerics;
using Content.Server._VG.Chemistry;
using Content.Server._VG.Disease;
using Content.Server._VG.Disease.Effects;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Objects;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Clothing.Components;
using Content.Shared.Clumsy.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Objects;

/// <summary>
///     vg13 code/game/objects/breakable.dm: take_damage() and try_break(), and everything that calls them: an item on
///     harm intent, an animal, being thrown into something, something thrown into it, hitting a mob with it, kicks and
///     bites. Also /obj/item/kick_act(), kicking items around, which the breaking of kicked items is part of.
/// </summary>
public sealed class VgBreakableSystem : SharedVgBreakableSystem
{
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgMetabolismSystem _metabolism = default!;
    [Dependency] private VgDiseaseSystem _disease = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;

    /// <summary>vg13 BREAKARMOR_FLIMSY and BREAKARMOR_MEDIUM.</summary>
    public const float ArmorFlimsy = 2f;
    public const float ArmorMedium = 10f;

    private static readonly ProtoId<ReagentPrototype> Gyro = "gyro";

    /// <summary>vg13 playsound(src, sound, 50, 1).</summary>
    private static readonly AudioParams Half = AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.5f)).WithVariation(0.1f);

    /// <summary>vg13 playsound(loc, "kick", 30, 1, -1) and "punch".</summary>
    private static readonly SoundSpecifier KickSound = new SoundPathSpecifier("/Audio/_VG/weapons/kick.ogg",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.3f)).WithVariation(0.1f).WithMaxDistance(6));
    private static readonly SoundSpecifier PunchSound = new SoundCollectionSpecifier("Punch",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.3f)).WithMaxDistance(6));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBreakableComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgBreakableComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgBreakableComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<VgBreakableComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<VgBreakableComponent, VgThrownImpactedEvent>(OnThrownImpacted);
        SubscribeLocalEvent<VgBreakableComponent, VgThrowImpactEvent>(OnHitBy);
        SubscribeLocalEvent<VgBreakableComponent, VgKickObjectEvent>(OnObjectKicked);
        SubscribeLocalEvent<VgBreakableComponent, VgBiteObjectEvent>(OnBitten);
        SubscribeLocalEvent<ItemComponent, VgKickObjectEvent>(OnItemKicked);
    }

    /// <summary>vg13 breakable_init(): health and maxHealth start the same if only one is given.</summary>
    private void OnMapInit(Entity<VgBreakableComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Health ??= ent.Comp.MaxHealth;
        ent.Comp.MaxHealth ??= ent.Comp.Health;
    }

    private void OnExamined(Entity<VgBreakableComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.DamagedExamineText is { } text && ent.Comp.Health < ent.Comp.MaxHealth)
            args.PushMarkup(Loc.GetString("vg-breakable-examine", ("text", Loc.GetString(text))));
    }

    #region take_damage() and try_break()

    /// <summary>
    ///     vg13 take_damage(incoming_damage, damage_type, skip_break, mute): returns the damage taken, 0 for a blow
    ///     that glanced off.
    /// </summary>
    public float TakeDamage(Entity<VgBreakableComponent> ent, float incoming, string damageType = "melee", bool skipBreak = false,
        bool mute = true)
    {
        var damage = ModifyIncomingDamage(ent.Comp, incoming, damageType);
        ent.Comp.Health = (ent.Comp.Health ?? 0) - damage;
        PlayHitSounds(ent, damage);
        if (damage <= 0)
            return damage;

        // Only if it isn't about to break.
        if (ent.Comp.Health > 0 && !mute && ent.Comp.TakeHitText2.Count > 0)
        {
            var message = Loc.GetString("vg-breakable-takes-hit", ("target", ent.Owner),
                ("word", Loc.GetString(_random.Pick(ent.Comp.TakeHitText2))));
            _popup.Visible(ent, message, message, null, PopupType.SmallCaution);
        }

        var ev = new VgBreakableDamagedEvent();
        RaiseLocalEvent(ent, ref ev);
        if (!skipBreak)
            TryBreak(ent);
        return damage;
    }

    /// <summary>
    ///     vg13 modify_incoming_damage(): nothing if the blow is no more than the armor or the resistance, otherwise
    ///     the blow less the resistance.
    /// </summary>
    public static float ModifyIncomingDamage(VgBreakableComponent comp, float incoming, string damageType)
    {
        var armor = comp.DamageArmorBy != null ? comp.DamageArmorBy.GetValueOrDefault(damageType) : comp.DamageArmor;
        var resist = comp.DamageResistBy != null ? comp.DamageResistBy.GetValueOrDefault(damageType) : comp.DamageResist;
        return incoming > MathF.Max(armor, resist) ? incoming - resist : 0;
    }

    /// <summary>vg13 play_hit_sounds(): nothing when it's about to break, on_broken() has a sound of its own.</summary>
    private void PlayHitSounds(Entity<VgBreakableComponent> ent, float damage)
    {
        if (ent.Comp.Health <= 0)
            return;

        if (damage > 0 && ent.Comp.DamagedSound != null)
            _audio.PlayPvs(ent.Comp.DamagedSound, ent, Half);
        else if (ent.Comp.GlancedSound != null)
            _audio.PlayPvs(ent.Comp.GlancedSound, ent, Half);
    }

    /// <summary>
    ///     vg13 generate_break_text(): how the sentence about the blow ends.
    /// </summary>
    public string BreakText(VgBreakableComponent? comp, bool glanced, bool suppressGlance = false)
    {
        if (glanced)
        {
            if (suppressGlance)
                return Loc.GetString("vg-breakable-end");
            return comp is { GlancesText.Count: > 0 }
                ? Loc.GetString("vg-breakable-end-glances-word", ("word", Loc.GetString(_random.Pick(comp.GlancesText))))
                : Loc.GetString("vg-breakable-end-glances");
        }

        // No "cracking it" when it breaks: on_broken() says "The object shatters!" next.
        return comp is { Health: > 0, TakeHitText.Count: > 0 }
            ? Loc.GetString("vg-breakable-end-hit", ("word", Loc.GetString(_random.Pick(comp.TakeHitText))))
            : Loc.GetString("vg-breakable-end");
    }

    /// <summary>
    ///     vg13 try_break(propelparams, hit_atom): breaks at no health (its fragments and contents going the way it
    ///     was propelled), otherwise it's the object that is propelled. Returns whether it broke.
    /// </summary>
    public bool TryBreak(Entity<VgBreakableComponent> ent, VgPropel? propel = null, EntityUid? hitAtom = null)
    {
        if (TerminatingOrDeleted(ent))
            return true;

        if (ent.Comp.Health is { } health && health <= 0)
        {
            var broken = new VgBreakableBreakingEvent();
            RaiseLocalEvent(ent, ref broken);
            if (broken.Handled)
                return true;

            OnBroken(ent, propel, hitAtom);
            QueueDel(ent);
            return true;
        }

        if (propel is { } p)
            _tile.ThrowAt(ent, p.Dir, p.Range, p.Speed);
        return false;
    }

    /// <summary>vg13 on_broken().</summary>
    private void OnBroken(Entity<VgBreakableComponent> ent, VgPropel? propel, EntityUid? hitAtom)
    {
        var coords = _transform.GetMoverCoordinates(ent);

        // drop_fragments(): one of each unless the amounts match the list.
        var comp = ent.Comp;
        var oneEach = comp.FragmentAmounts == null || comp.FragmentAmounts.Count != comp.Fragments.Count;
        for (var i = 0; i < comp.Fragments.Count; i++)
        {
            var amount = oneEach ? 1 : comp.FragmentAmounts![i];
            for (var n = 0; n < amount; n++)
            {
                var fragment = Spawn(comp.Fragments[i], coords);
                if (propel is { } p)
                    _tile.ThrowAt(fragment, p.Dir, p.Range, p.Speed);
            }
        }

        // drop_contents(): the items inside it.
        foreach (var container in Containers(ent))
        {
            foreach (var content in new List<EntityUid>(container.ContainedEntities))
            {
                if (!HasComp<ItemComponent>(content) || !Container.Remove(content, container, force: true, destination: coords))
                    continue;

                if (propel is { } p)
                    _tile.ThrowAt(content, p.Dir, p.Range, p.Speed);
            }
        }

        // spill_reagents(): onto what it hit, if that isn't the floor, then onto the floor.
        if (TryComp<SolutionManagerComponent>(ent, out var manager))
        {
            foreach (var (_, soln) in _solutions.EnumerateSolutions((ent.Owner, manager)))
            {
                var solution = _solutions.SplitSolution(soln, soln.Comp.Solution.Volume);
                if (solution.Volume <= 0)
                    continue;

                if (hitAtom is { } hit && !TerminatingOrDeleted(hit))
                    _reactive.DoEntityReaction(hit, solution, ReactionMethod.Touch);
                _puddle.TrySpillAt(coords, solution, out _, sound: false);
            }
        }

        if (comp.BreaksText is { } breaks)
        {
            var message = Loc.GetString("vg-breakable-takes-hit", ("target", ent.Owner), ("word", Loc.GetString(breaks)));
            _popup.Visible(ent, message, message, null, PopupType.MediumCaution);
        }

        if ((comp.BreaksSound ?? comp.DamagedSound) is { } sound)
            _audio.PlayPvs(sound, coords, Half);
    }

    /// <summary>
    ///     vg13 get_total_scaled_w_class(scalepower): the weight class of the object and of each item in it, each
    ///     raised to the power, summed.
    /// </summary>
    public float TotalScaledWClass(EntityUid uid, float power = 3)
    {
        var total = MathF.Pow(WClass(uid) ?? 3, power);
        foreach (var container in Containers(uid))
        {
            foreach (var content in container.ContainedEntities)
            {
                if (WClass(content) is { } inner)
                    total += MathF.Pow(inner, power);
            }
        }

        return total;
    }

    private IEnumerable<Robust.Shared.Containers.BaseContainer> Containers(EntityUid uid)
    {
        if (!TryComp<Robust.Shared.Containers.ContainerManagerComponent>(uid, out var manager))
            yield break;

        foreach (var container in Container.GetAllContainers(uid, manager))
        {
            yield return container;
        }
    }

    /// <summary>vg13 w_class, from SS14's item size (tiny 1 to huge 5, W_CLASS_GIANT 20). Null for what isn't an item.</summary>
    public float? WClass(EntityUid uid)
    {
        if (!TryComp<ItemComponent>(uid, out var item))
            return null;

        return item.Size.Id switch
        {
            "Tiny" => 1,
            "Small" => 2,
            "Normal" => 3,
            "Large" => 4,
            "Huge" => 5,
            _ => 20,
        };
    }

    #endregion

    #region The blows

    /// <summary>
    ///     vg13 handle_item_attack(): the item's force (as energy if it burns), then the item itself takes the blow if
    ///     it's breakable in melee.
    /// </summary>
    protected override void ItemAttack(Entity<VgBreakableComponent> ent, EntityUid weapon, EntityUid user)
    {
        _combat.AttackAnimation(user, ent, weapon);
        _combat.DelayNextAttack(user, TimeSpan.FromSeconds(1));

        var (force, brute) = Force(weapon);
        var glanced = TakeDamage(ent, force, brute ? "melee" : "energy", skipBreak: true) <= 0;
        if (TryComp<MeleeWeaponComponent>(weapon, out var melee) && melee.HitSound != null)
            _audio.PlayPvs(melee.HitSound, ent, Half);

        _popup.Visible(user,
            Loc.GetString("vg-breakable-attack", ("user", Identity.Entity(user, EntityManager)), ("target", ent.Owner),
                ("item", weapon), ("end", BreakText(ent.Comp, glanced, true))),
            Loc.GetString("vg-breakable-attack-self", ("target", ent.Owner), ("item", weapon), ("end", BreakText(ent.Comp, glanced))),
            null, PopupType.SmallCaution);
        TryBreak(ent);

        // The weapon as well, on its own force, capped so a strong weapon needn't be strongly armored too.
        if (brute && TryComp<VgBreakableComponent>(weapon, out var weaponBreakable) && weaponBreakable.AsMelee)
            TakeDamage((weapon, weaponBreakable), MathF.Min(force, ArmorMedium), mute: false);
    }

    /// <summary>vg13 W.force and whether W.damtype is BRUTE (anything that isn't burn counts as melee).</summary>
    private (float Force, bool Brute) Force(EntityUid weapon)
    {
        if (!TryComp<MeleeWeaponComponent>(weapon, out var melee))
            return (0, true);

        var dict = melee.Damage.DamageDict;
        var burn = dict.GetValueOrDefault(VgDamageTranslation.Burn).Float();
        return (melee.Damage.GetTotal().Float(), burn <= 0 || burn < dict.GetValueOrDefault(VgDamageTranslation.Brute).Float());
    }

    /// <summary>
    ///     vg13 /obj/attack_animal(): a simple animal's attack. People's go through <see cref="ItemAttack"/>.
    /// </summary>
    private void OnAttacked(Entity<VgBreakableComponent> ent, ref AttackedEvent args)
    {
        if (HasComp<VgIntentComponent>(args.User) || !ent.Comp.Unarmed || args.Used != args.User ||
            !TryComp<MeleeWeaponComponent>(args.User, out var melee) || Container.IsEntityInContainer(ent))
        {
            return;
        }

        var damage = melee.Damage.GetTotal().Float();
        if (damage <= 0)
            return;

        var glanced = TakeDamage(ent, damage, skipBreak: true) <= 0;
        _popup.Visible(args.User,
            Loc.GetString("vg-breakable-animal", ("user", args.User), ("target", ent.Owner), ("end", BreakText(ent.Comp, glanced, true))),
            Loc.GetString("vg-breakable-animal-self", ("target", ent.Owner), ("end", BreakText(ent.Comp, glanced))),
            null, PopupType.SmallCaution);
        TryBreak(ent);
    }

    /// <summary>
    ///     vg13 obj/item/attack(), after attacked_by(): an item breakable in melee and on mobs takes the recoil of the
    ///     blow it dealt, and what's in it spills on whoever it broke on.
    /// </summary>
    private void OnMeleeHit(Entity<VgBreakableComponent> ent, ref MeleeHitEvent args)
    {
        if (!args.IsHit || !ent.Comp.AsMelee || !ent.Comp.Mob)
            return;

        var (power, brute) = Force(ent);
        if (power <= 0 || !brute)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (!HasComp<MobStateComponent>(hit))
                continue;

            TakeDamage(ent, MathF.Min(power, ArmorMedium), skipBreak: true, mute: false);
            TryBreak(ent, hitAtom: hit);
            return;
        }
    }

    /// <summary>
    ///     vg13 /obj/throw_impact(): the thing thrown takes 5 x its weight / speed, half that coming down on a floor.
    /// </summary>
    private void OnThrownImpacted(Entity<VgBreakableComponent> ent, ref VgThrownImpactedEvent args)
    {
        if (!ent.Comp.AsThrown || !ent.Comp.Mob && args.Hit is { } mob && HasComp<MobStateComponent>(mob))
            return;

        // Caught mid-flight.
        if (Container.IsEntityInContainer(ent))
            return;

        var damage = 5 * TotalScaledWClass(ent, 1) / (args.Speed > 0 ? args.Speed : 1);
        if (args.Hit == null && OnFloor(ent))
            TakeDamage(ent, damage / 2, skipBreak: true);
        else
            TakeDamage(ent, damage, skipBreak: true, mute: false);
        TryBreak(ent, hitAtom: args.Hit);
    }

    /// <summary>vg13 istype(impacted_atom, /turf/simulated/floor): a floor tile, not space.</summary>
    private bool OnFloor(EntityUid uid)
    {
        var xform = Transform(uid);
        return TryComp<MapGridComponent>(xform.GridUid, out var grid) &&
               _map.TryGetTileRef(xform.GridUid.Value, grid, xform.Coordinates, out var tile) && !tile.Tile.IsEmpty;
    }

    /// <summary>
    ///     vg13 /obj/hitby(): something thrown hits it. A mob counts its size x 3 + 1, an object its throwforce or
    ///     its squared weight + 1, as a bullet.
    /// </summary>
    private void OnHitBy(Entity<VgBreakableComponent> ent, ref VgThrowImpactEvent args)
    {
        if (args.Caught || !ent.Comp.Unarmed && !ent.Comp.Weapon)
            return;

        float damage;
        if (HasComp<MobStateComponent>(args.Thrown))
        {
            if (!ent.Comp.Mob)
                return;

            // vg13 SIZE_NORMAL is 3.
            damage = 3 * 3 + 1;
        }
        else
        {
            damage = MathF.Max(_tile.ThrowStats(args.Thrown)?.Force ?? 1f, TotalScaledWClass(args.Thrown, 2) + 1);
        }

        TakeDamage(ent, damage, "bullet");
    }

    #endregion

    #region Kicks and bites

    /// <summary>vg13 get_strength(): 1, and one more each for hulk, the strong gene and a sportiness of 5.</summary>
    public float Strength(EntityUid mob)
    {
        return 1 + (_tile.ThrowMult(mob) - 1) * 2;
    }

    /// <summary>vg13 roundhouse_kick(): Walker Syndrome at work, or gyro in the blood.</summary>
    public bool Roundhouse(EntityUid kicker)
    {
        foreach (var disease in _disease.Diseases(kicker).Values)
        {
            foreach (var effect in disease.Effects)
            {
                if (effect.Count > 0 && effect is VgEffectWalker)
                    return true;
            }
        }

        return _metabolism.HasReagent(kicker, Gyro);
    }

    /// <summary>
    ///     vg13 get_obj_kick_damage(): 5 a level of strength, 5 more for a roundhouse, the shoes' bonus.
    /// </summary>
    public float KickDamage(EntityUid kicker)
    {
        var damage = Strength(kicker) * 5;
        if (Roundhouse(kicker))
            damage += 5;
        if (_inventory.TryGetSlotEntity(kicker, "shoes", out var shoes) && _clothing.Get(shoes.Value) is { } stats)
            damage += stats.KickDamage;
        return damage;
    }

    /// <summary>
    ///     vg13 get_kick_power(): how far a kick sends it, 10 a level of strength less its cubed weight / 7.
    /// </summary>
    public float KickPower(EntityUid kicker, EntityUid target)
    {
        return MathF.Max(Strength(kicker) * 10 - MathF.Round(TotalScaledWClass(target, 3) / 7), 1);
    }

    /// <summary>vg13 get_dir(kicker, src), or the way the kicker faces standing on it.</summary>
    private Vector2 KickDir(EntityUid kicker, EntityUid target)
    {
        var offset = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(kicker);
        var dir = offset.LengthSquared() < 0.25f ? Transform(kicker).LocalRotation.GetDir() : offset.GetDir();
        return dir.ToVec();
    }

    /// <summary>
    ///     vg13 foot_impact(): brute to a foot, for kicking something that doesn't give. vg13's shoes all pass the
    ///     damage through (impact_dampen() is overridden by none).
    /// </summary>
    public bool FootImpact(EntityUid kicker, float damage)
    {
        if (damage <= 0)
            return false;

        var spec = new DamageSpecifier();
        spec.DamageDict[VgDamageTranslation.Brute] = damage;
        _damageable.TryChangeDamage(kicker, spec.WithVgZone(_random.Prob(0.5f) ? VgLimbs.LeftFoot : VgLimbs.RightFoot));
        return true;
    }

    /// <summary>
    ///     vg13 /obj/item/kick_act(): kick items around. Something fastened down or too heavy (over medium, a class
    ///     more per level of strength) strains a muscle 70% of the time; anything else flies get_kick_power() tiles,
    ///     taking the kick first if it's breakable.
    /// </summary>
    private void OnItemKicked(Entity<ItemComponent> ent, ref VgKickObjectEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var user = args.User;
        var identity = Identity.Entity(user, EntityManager);

        // vg13 /obj/item/clothing/shoes/kick_act(): kicked onto the feet, if they go on.
        if (TryComp<ClothingComponent>(ent, out var clothing) && (clothing.Slots & SlotFlags.FEET) != 0 &&
            _inventory.TryEquip(user, ent, "shoes", silent: true))
        {
            _popup.Visible(user, Loc.GetString("vg-kick-shoes-on", ("user", identity), ("target", ent.Owner)),
                Loc.GetString("vg-kick-shoes-on-self", ("target", ent.Owner)), null);
            return;
        }

        _audio.PlayPvs(KickSound, ent);
        var strength = Strength(user);
        if (Transform(ent).Anchored || (WClass(ent) ?? 3) > 3 + strength)
        {
            _popup.Visible(user, Loc.GetString("vg-kick-item-attempt", ("user", identity), ("target", ent.Owner)),
                Loc.GetString("vg-kick-item-attempt-self", ("target", ent.Owner)), null, PopupType.MediumCaution);
            if (_random.Prob(0.7f) && FootImpact(user, _random.Next(1, 5)))
                _popup.Self(user, Loc.GetString("vg-kick-item-strain"), null, PopupType.MediumCaution);
            return;
        }

        var dir = KickDir(user, ent);
        var power = KickPower(user, ent);
        var breakable = CompOrNull<VgBreakableComponent>(ent);
        var unarmed = breakable is { Unarmed: true };
        var glanced = true;
        if (unarmed)
            glanced = TakeDamage((ent, breakable!), KickDamage(user), skipBreak: true) <= 0;

        var end = BreakText(breakable, glanced, true);
        _popup.Visible(user, Loc.GetString("vg-kick-item", ("user", identity), ("target", ent.Owner), ("end", end)),
            Loc.GetString("vg-kick-item-self", ("target", ent.Owner), ("end", end)), null, PopupType.MediumCaution);

        var broken = unarmed && TryBreak((ent, breakable!), new VgPropel(dir, power, 1));
        if (power >= 1 && !broken)
            _tile.ThrowAt(ent, dir, power, 1);
    }

    /// <summary>
    ///     vg13 /obj/kick_act(): kicking a breakable object that isn't an item. The foot takes BREAKARMOR_FLIMSY back
    ///     unless it broke, the kick was a roundhouse or the kicker is a hulk.
    /// </summary>
    private void OnObjectKicked(Entity<VgBreakableComponent> ent, ref VgKickObjectEvent args)
    {
        if (args.Handled || HasComp<ItemComponent>(ent) || !ent.Comp.Unarmed)
            return;

        args.Handled = true;
        var user = args.User;
        var identity = Identity.Entity(user, EntityManager);
        if (_statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user) && _random.Prob(0.2f))
        {
            _popup.Visible(user, Loc.GetString("vg-kick-trip", ("user", identity), ("target", ent.Owner)),
                Loc.GetString("vg-kick-trip-self", ("target", ent.Owner)), null);
            var trip = _random.Next(1, 11);
            _status.Knockdown(user, trip);
            _status.Stun(user, trip);
            return;
        }

        var roundhouse = Roundhouse(user);
        var recoil = roundhouse || VgMutations.Has(EntityManager, user, VgMutations.Hulk) ? 0 : ArmorFlimsy;
        _audio.PlayPvs(PunchSound, ent);
        var glanced = TakeDamage(ent, KickDamage(user), skipBreak: true) <= 0;
        var verb = roundhouse ? "vg-kick-object-roundhouse" : "vg-kick-object";
        _popup.Visible(user,
            Loc.GetString(verb, ("user", identity), ("target", ent.Owner), ("end", BreakText(ent.Comp, glanced, true))),
            Loc.GetString(verb + "-self", ("target", ent.Owner), ("end", BreakText(ent.Comp, glanced))),
            null, PopupType.SmallCaution);

        var dir = KickDir(user, ent);
        var power = KickPower(user, ent);
        VgPropel? propel = power < 1 ? null : new VgPropel(dir, power, 1);
        if (propel == null)
            power = 0;

        if (TryBreak(ent, propel))
            recoil = 0;
        else if (power > 0 && !Transform(ent).Anchored)
            _tile.ThrowAt(ent, dir, power, 1);

        if (recoil > 0)
            FootImpact(user, recoil);
    }

    /// <summary>
    ///     vg13 /obj/bite_act(): BREAKARMOR_FLIMSY of a bite. One that glances off hurts the biter's mouth as much.
    /// </summary>
    private void OnBitten(Entity<VgBreakableComponent> ent, ref VgBiteObjectEvent args)
    {
        if (args.Handled || !ent.Comp.Unarmed)
            return;

        args.Handled = true;
        var user = args.User;
        var glanced = TakeDamage(ent, ArmorFlimsy, skipBreak: true) <= 0;
        _popup.Visible(user,
            Loc.GetString("vg-bite-object", ("user", Identity.Entity(user, EntityManager)), ("target", ent.Owner)),
            glanced
                ? Loc.GetString("vg-bite-object-ouch", ("target", ent.Owner))
                : Loc.GetString("vg-bite-object-self", ("target", ent.Owner), ("end", BreakText(ent.Comp, false))),
            null, PopupType.SmallCaution);
        TryBreak(ent);
        if (!glanced)
            return;

        var spec = new DamageSpecifier();
        spec.DamageDict[VgDamageTranslation.Brute] = ArmorFlimsy;
        _damageable.TryChangeDamage(user, spec.WithVgZone(VgLimbs.Head));
    }

    #endregion
}

/// <summary>vg13 /datum/throwparams: which way, how far and how fast a blow sends something.</summary>
public readonly record struct VgPropel(Vector2 Dir, float Range, float Speed);

/// <summary>vg13 damaged_updates(): raised on a breakable object that took damage.</summary>
[ByRefEvent]
public readonly record struct VgBreakableDamagedEvent;

/// <summary>
///     Raised on a breakable object out of health, for one with a vg13 try_break() of its own (a camera comes apart
///     instead). Unhandled, it breaks: fragments, contents, reagents, and it's gone.
/// </summary>
[ByRefEvent]
public record struct VgBreakableBreakingEvent(bool Handled = false);
