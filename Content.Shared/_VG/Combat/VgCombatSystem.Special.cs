using Content.Shared._VG.Genetics;
using System.Numerics;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Random;
using Content.Shared.Clumsy.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 special attacks (human_attackhand.dm kick_act()/bite_act(), other_mobs.dm handleSpecialAttack()): with
///     kick or bite toggled on, an empty-handed harm-intent click on a mob kicks or bites it instead of punching.
/// </summary>
public sealed partial class VgCombatSystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private Content.Shared.Throwing.ThrowingSystem _throwing = default!;
    [Dependency] private VgClothingSystem _clothing = default!;

    private static readonly SoundSpecifier PunchSound = new SoundCollectionSpecifier("Punch");
    private static readonly SoundSpecifier BiteSound = new SoundPathSpecifier("/Audio/_VG/weapons/bite.ogg");

    private const int SaltKick = 3;

    /// <summary>
    ///     vg13 throw_strength = 3 * get_strength(), for an ordinary human.
    /// </summary>
    private const float KickThrowRange = 3;
    private const int SaltBite = 4;

    /// <summary>
    ///     vg13 kick_act(): delayNextAttack(20), kicks are slow.
    /// </summary>
    private static readonly TimeSpan KickDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     vg13 handleSpecialAttack(): delayNextAttack(10) for a bite.
    /// </summary>
    private static readonly TimeSpan BiteDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    ///     vg13 set_attack_type(): pressing kick or bite toggles it on, and again (or the other one) off.
    /// </summary>
    public void ToggleAttackType(EntityUid? uid, VgAttackType type)
    {
        if (!TryComp<VgIntentComponent>(uid, out var comp))
            return;

        comp.AttackType = comp.AttackType == type ? VgAttackType.Normal : type;
        Dirty(uid.Value, comp);
    }

    /// <summary>vg13 in_throw_mode.</summary>
    public bool InThrowMode(EntityUid uid)
    {
        return TryComp<VgIntentComponent>(uid, out var comp) && comp.ThrowMode;
    }

    /// <summary>
    ///     vg13 throw_mode_on() and throw_mode_off(), or toggle_throw_mode() with no value: throw mode needs hands.
    /// </summary>
    public void SetThrowMode(EntityUid? uid, bool? on)
    {
        if (!TryComp<VgIntentComponent>(uid, out var comp))
            return;

        var value = on ?? !comp.ThrowMode;
        if (value == comp.ThrowMode)
            return;

        if (value && _hands.GetHandCount(uid.Value) == 0)
        {
            _vgPopup.Self(uid.Value, Loc.GetString("vg-throw-no-hands"), uid.Value, Content.Shared.Popups.PopupType.SmallCaution);
            return;
        }

        comp.ThrowMode = value;
        Dirty(uid.Value, comp);
    }

    private void ResetAttackType(EntityUid uid, VgIntentComponent comp)
    {
        if (comp.AttackType == VgAttackType.Normal)
            return;

        comp.AttackType = VgAttackType.Normal;
        Dirty(uid, comp);
    }

    /// <summary>
    ///     vg13 UnarmedAttack() → handleSpecialAttack(): on harm intent, the toggled kick or bite. Returns false to punch
    ///     instead; a kick or bite you can't do (no feet, mouth covered) also turns itself off, as in vg13.
    /// </summary>
    private bool TrySpecialAttack(EntityUid user, EntityUid target, VgIntentComponent comp)
    {
        if (comp.Intent != VgIntent.Harm || comp.AttackType == VgAttackType.Normal || HasComp<PacifiedComponent>(user))
            return false;

        switch (comp.AttackType)
        {
            case VgAttackType.Kick:
                if (!CanKick(user, target))
                {
                    ResetAttackType(user, comp);
                    return false;
                }

                Kick(user, target, comp);
                return true;
            case VgAttackType.Bite:
                if (!CanBite(user))
                {
                    ResetAttackType(user, comp);
                    return false;
                }

                DelayNextAttack(user, BiteDelay);
                Bite(user, target, comp);
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 can_kick(): both feet, and the target isn't inside something.
    /// </summary>
    public bool CanKick(EntityUid user, EntityUid target)
    {
        if (_container.IsEntityInContainer(target))
            return false;

        if (!TryComp<VgBodyComponent>(user, out var body))
            return true;

        return HasFoot(body, VgLimbs.LeftFoot) && HasFoot(body, VgLimbs.RightFoot);
    }

    private static bool HasFoot(VgBodyComponent body, string zone)
    {
        return body.Limbs.TryGetValue(zone, out var foot) && foot.IsExisting;
    }

    /// <summary>
    ///     vg13 can_bite(): a head, with nothing worn over the mouth.
    /// </summary>
    public bool CanBite(EntityUid user)
    {
        if (TryComp<VgBodyComponent>(user, out var body) &&
            (!body.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.IsExisting))
        {
            return false;
        }

        foreach (var slot in new[] { "head", "mask" })
        {
            if (_inventory.TryGetSlotEntity(user, slot, out var item) &&
                _clothing.Get(item.Value) is { } clothing &&
                (clothing.CoverageFlags & VgBodyParts.Mouth) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     vg13 human kick_act(): 0-7 brute, or a stomp for up to 14 that half ignores armor on someone lying down. A big
    ///     enough kick may knock them down. Clumsy people sometimes trip instead.
    /// </summary>
    private void Kick(EntityUid user, EntityUid target, VgIntentComponent comp)
    {
        DelayNextAttack(user, KickDelay);

        var userIdentity = Identity.Entity(user, EntityManager);
        var targetIdentity = Identity.Entity(target, EntityManager);
        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, GetNetEntity(target).Id, SaltKick);

        if (_statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user) && random.Prob(20))
        {
            var trip = random.Next(1, 11);
            _vgPopup.Visible(user,
                Loc.GetString("vg-kick-trip", ("user", userIdentity), ("target", targetIdentity)),
                Loc.GetString("vg-kick-trip-self", ("target", targetIdentity)),
                null);
            _status.Knockdown(user, trip);
            _status.Stun(user, trip);
            return;
        }

        var stomping = _standing.IsDown(target);
        var damage = random.Next(0, 8);
        var knockout = damage;
        var armorModifier = 1f;
        var verb = "vg-kick-verb-kicks";
        if (stomping)
        {
            armorModifier = 0.5f;
            damage += random.Next(0, 8);
            verb = "vg-kick-verb-stomps";
        }

        if (damage == 0)
        {
            _audio.PlayPvs(MissSound, target);
            Visible(user, target, Loc.GetString("vg-kick-miss", ("user", userIdentity), ("target", targetIdentity)));
            return;
        }

        AttackAnimation(user, target, user);

        // vg13 kick_act(): a hulk kicks 3 harder and is 3 likelier to knock down.
        if (VgMutations.Has(EntityManager, user, VgMutations.Hulk))
        {
            damage += 3;
            knockout += 3;
        }

        // vg13 bonus_kick_damage: jackboots and the like.
        if (_inventory.TryGetSlotEntity(user, "shoes", out var shoes) && _clothing.Get(shoes.Value) is { } shoeStats)
            damage += (int) shoeStats.KickDamage;

        _audio.PlayPvs(PunchSound, target);
        Visible(user, target, Loc.GetString("vg-kick-hit",
            ("user", userIdentity), ("target", targetIdentity), ("verb", Loc.GetString(verb))));

        var spec = new DamageSpecifier(_proto.Index(PunchDamageType), damage)
            .WithVgAttack(VgArmorType.Melee, ZoneFor(target, comp), absorb: true);
        spec.VgArmorModifier = armorModifier;
        _damageable.TryChangeDamage(target, spec, origin: user);

        if (knockout >= 7 && random.Prob(33))
        {
            Visible(user, target, Loc.GetString("vg-kick-weaken", ("user", userIdentity), ("target", targetIdentity)));
            _status.Knockdown(target, 3);
        }

        // vg13: kicking someone you have in a grab lets go and sends them flying.
        if (!stomping && TryComp<VgGrabberComponent>(user, out var grabber) && grabber.Victim == target)
            KickAway(user, target);

        // vg13 after_special_attack(): a landed kick pushes you off the other way in zero-g.
        PushOff(user, target);
    }

    /// <summary>
    ///     vg13 human bite_act(): 1-5 brute. Armor doesn't stop a bite, though absorbing armor soaks it up.
    /// </summary>
    private void Bite(EntityUid user, EntityUid target, VgIntentComponent comp)
    {
        var userIdentity = Identity.Entity(user, EntityManager);
        var targetIdentity = Identity.Entity(target, EntityManager);
        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, GetNetEntity(target).Id, SaltBite);

        var spec = new DamageSpecifier(_proto.Index(PunchDamageType), random.Next(1, 6))
            .WithVgAttack(VgArmorType.Melee, ZoneFor(target, comp), absorb: true);
        spec.VgArmorModifier = 0;

        _audio.PlayPvs(BiteSound, target);
        AttackAnimation(user, target, user);
        Visible(user, target, Loc.GetString("vg-bite-hit", ("user", userIdentity), ("target", targetIdentity)));
        _damageable.TryChangeDamage(target, spec, origin: user);
    }

    /// <summary>
    ///     vg13 ran_zone(): roughly the aimed zone.
    /// </summary>
    private string? ZoneFor(EntityUid target, VgIntentComponent comp)
    {
        return HasComp<VgBodyComponent>(target) ? _body.RandomZone(target, comp.Zone) : null;
    }

    /// <summary>
    ///     vg13 kick_act() with the victim in a grab: the grab goes and they're thrown 3 tiles (3 * get_strength()) the
    ///     way the kicker faces, or away from the kicker if they're on another tile.
    /// </summary>
    private void KickAway(EntityUid user, EntityUid target)
    {
        _grab.Release(user);

        var away = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(user);
        var dir = away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : _transform.GetWorldRotation(user).ToWorldVec();
        _throwing.TryThrow(target, dir * KickThrowRange, user: user, recoil: false, pushbackRatio: 0);
    }

    private void PushOff(EntityUid user, EntityUid target)
    {
        if (!_gravity.IsWeightless(user))
            return;

        var away = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(target);
        if (away.LengthSquared() < 0.01f)
            return;

        _physics.SetLinearVelocity(user, Vector2.Normalize(away));
    }

    /// <summary>
    ///     vg13 /atom/kick_act() on something that isn't a mob: a toggled kick on harm intent. Whatever answers
    ///     <see cref="VgKickObjectEvent"/> (a barrel) handles it; anything else gets the normal click, as in vg13.
    /// </summary>
    private bool TryKickObject(EntityUid user, EntityUid target, VgIntentComponent comp)
    {
        if (comp.Intent != VgIntent.Harm || comp.AttackType == VgAttackType.Normal || HasComp<PacifiedComponent>(user))
            return false;

        // vg13 /obj/bite_act(): a toggled bite on something breakable.
        if (comp.AttackType == VgAttackType.Bite)
        {
            if (!CanBite(user) || !TryComp<Content.Shared._VG.Objects.VgBreakableComponent>(target, out var bitten) || !bitten.Unarmed)
                return false;

            // The server's: the client only knows the click is taken.
            if (_net.IsClient)
                return true;

            var bite = new Content.Shared._VG.Objects.VgBiteObjectEvent(user);
            RaiseLocalEvent(target, ref bite);
            if (!bite.Handled)
                return false;

            DelayNextAttack(user, BiteDelay);
            AttackAnimation(user, target, user);
            return true;
        }

        if (comp.AttackType != VgAttackType.Kick || !CanKick(user, target))
            return false;

        // vg13 /obj/item/kick_act() and /obj/kick_act(): items are kicked around, breakable objects kicked in. The
        // server does it; the client only knows the click is taken (and doesn't pick the item up instead).
        if (_net.IsClient && (HasComp<Content.Shared.Item.ItemComponent>(target) ||
                              HasComp<Content.Shared._VG.Objects.VgBreakableComponent>(target)))
        {
            return true;
        }

        var ev = new VgKickObjectEvent(user);
        RaiseLocalEvent(target, ref ev);
        if (!ev.Handled)
            return false;

        DelayNextAttack(user, KickDelay);
        AttackAnimation(user, target, user);
        return true;
    }

    /// <summary>
    ///     vg13 <c>A.kick_act(user)</c> from code (Walker Syndrome): kicks a mob, or an object that answers
    ///     <see cref="VgKickObjectEvent"/>, whatever the kicker's intent. Server only.
    /// </summary>
    public bool KickAct(EntityUid user, EntityUid target)
    {
        if (!TryComp<VgIntentComponent>(user, out var comp) || !CanKick(user, target))
            return false;

        if (HasComp<MobStateComponent>(target))
        {
            Kick(user, target, comp);
            return true;
        }

        var ev = new VgKickObjectEvent(user);
        RaiseLocalEvent(target, ref ev);
        if (ev.Handled)
            AttackAnimation(user, target, user);
        return ev.Handled;
    }
}

/// <summary>vg13 kick_act(): <see cref="User"/> kicked this. Set <see cref="Handled"/> if it did something.</summary>
[ByRefEvent]
public record struct VgKickObjectEvent(EntityUid User, bool Handled = false);

