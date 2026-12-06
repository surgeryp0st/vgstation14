using Content.Shared._VG.Body;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Server.Popups;
using Content.Shared.Clumsy.Components;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/proc/eyestab() (items.dm): a fork (or spork) in the eye. 3-4 damage to the eyes, which bleed once
///     bruised and half the time make the victim drop what they hold, blurred, paralysed and knocked down; 7 brute to
///     the head; and blurred eyes either way. Anything over the eyes stops it, and a clumsy stabber gets their own half
///     the time.
/// </summary>
public sealed class VgEyestabSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private VgCombatSystem _combat = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;
    [Dependency] private VgStatusSystem _vgStatus = default!;

    private static readonly ProtoId<DamageTypePrototype> Brute = "Brute";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgUtensilComponent, VgEyestabEvent>((uid, _, args) => Eyestab(uid, args.User, args.Target));
    }

    public void Eyestab(EntityUid item, EntityUid user, EntityUid target)
    {
        if (_statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(user) && _random.Prob(0.5f))
            target = user;

        if (EyeCover(target) is { } cover)
        {
            _vgPopup.Self(user, Loc.GetString("vg-eyestab-covered", ("item", cover)), null);
            return;
        }

        VgOrgan? eyes = null;
        if (TryComp<VgBodyComponent>(target, out var body) && !_body.TryGetOrgan((target, body), VgOrgans.Eyes, out eyes))
        {
            _vgPopup.Self(user, Loc.GetString("vg-eyestab-no-eyes", ("target", target)), null);
            return;
        }

        if (target != user)
        {
            _combat.AttackAnimation(user, target, item);
            // vg13: the bystanders, the victim and the stabber each get their own message.
            var others = Filter.PvsExcept(user).RemovePlayerByAttachedEntity(target);
            _popup.PopupEntity(Loc.GetString("vg-eyestab-others", ("user", user), ("target", target), ("item", item)),
                target, others, true, PopupType.MediumCaution);
            _vgPopup.Self(user, Loc.GetString("vg-eyestab-self", ("target", target), ("item", item)), null);
            _vgPopup.Self(target, Loc.GetString("vg-eyestab-victim", ("user", user), ("item", item)), null, PopupType.LargeCaution);
        }
        else
        {
            _vgPopup.Visible(user, Loc.GetString("vg-eyestab-yourself-others", ("user", user), ("item", item)),
                Loc.GetString("vg-eyestab-yourself", ("item", item)), null);
        }

        if (body != null && eyes != null)
        {
            _body.AdjustOrganDamage((target, body), eyes, _random.Next(3, 5));
            var alive = !_mobState.IsDead(target);
            if (eyes.Damage >= eyes.MinBruisedDamage)
            {
                if (alive && eyes.Robotic <= 1)
                    _vgPopup.Self(target, Loc.GetString("vg-eyestab-bleed"), null);
                if (_random.Prob(0.5f))
                {
                    if (alive)
                    {
                        _vgPopup.Self(target, Loc.GetString("vg-eyestab-clutch"), null);
                        if (_hands.GetActiveItem(target) is { } held)
                            _hands.TryDrop(target, held);
                    }
                    AddBlur(target, 10);
                    _vgStatus.Paralyse(target, 1);
                    _vgStatus.Knockdown(target, 4);
                    _vgStatus.Stun(target, 4);
                }
                if (eyes.Damage >= eyes.MinBrokenDamage && alive)
                    _vgPopup.Self(target, Loc.GetString("vg-eyestab-blind"), null);
            }
        }

        var damage = new DamageSpecifier(_proto.Index(Brute), 7).WithVgZone(VgLimbs.Head);
        _damageable.TryChangeDamage(target, damage, origin: user);
        AddBlur(target, _random.Next(3, 5));
    }

    /// <summary>vg13 get_body_part_coverage(EYES): glasses, or a hat or mask over the eyes.</summary>
    private EntityUid? EyeCover(EntityUid target)
    {
        if (_inventory.TryGetSlotEntity(target, "eyes", out var glasses))
            return glasses;

        foreach (var slot in new[] { "head", "mask" })
        {
            if (_inventory.TryGetSlotEntity(target, slot, out var item) &&
                _clothing.Get(item.Value) is { } vg && (vg.CoverageFlags & VgBodyParts.Eyes) != 0)
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>vg13 <c>eye_blurry += amount</c>.</summary>
    private void AddBlur(EntityUid uid, float amount)
    {
        var current = TryComp<VgStatusComponent>(uid, out var status) ? status.EyeBlurry : 0;
        _vgStatus.Blur(uid, current + amount);
    }
}
