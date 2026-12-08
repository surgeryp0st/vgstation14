using Content.Shared._VG.Body;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Clumsy.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 shields (the user, 2026-12-08: they replace SS14's Blocking): /mob/living/carbon/proc/check_shields(damage, A)
///     asks every held item, and a human's suit, whether it IsShield() and blocks (on_block()). An ordinary shield
///     blocks with prob(50 - damage / 3): "X blocks the Y with the Z!". Asked by everything vg13 asks it from: thrown
///     objects (PreImpact()), item attacks (attacked_by()), an empty hand (attack_hand()), animals (attack_animal()),
///     shots (bullet_act()), the syringe stab and the hypospray. Server-side, like the rest of combat.
/// </summary>
public sealed partial class VgShieldSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    /// <summary>vg13 'sound/effects/shieldbash.ogg' at volume 50.</summary>
    private static readonly SoundSpecifier BashSound = new SoundPathSpecifier("/Audio/_VG/Effects/shieldbash.ogg",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.5f)).WithVariation(0.1f));

    /// <summary>vg13: a shield is bashed at most once in 25 deciseconds.</summary>
    private static readonly TimeSpan BashCooldown = TimeSpan.FromSeconds(2.5);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgShieldComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgBucklerComponent, VgShieldBlockEvent>(OnBucklerBlock);
        SubscribeLocalEvent<VgEnergyShieldComponent, ItemToggleActivateAttemptEvent>(OnEnergyActivateAttempt);
        SubscribeLocalEvent<VgEnergyShieldComponent, ItemToggleDeactivateAttemptEvent>(OnEnergyDeactivateAttempt);
        SubscribeLocalEvent<VgEnergyShieldComponent, ItemToggledEvent>(OnEnergyToggled);
    }

    /// <summary>
    ///     vg13 check_shields(damage, A): whether something the mob holds (or, on a human, wears as a suit) blocked
    ///     <paramref name="blocked"/>, the thing coming at it: an item, a projectile or a mob.
    /// </summary>
    public bool CheckShields(EntityUid mob, float damage, EntityUid blocked)
    {
        // vg13 /mob/living/carbon: mobs with hands.
        if (_net.IsClient || !TryComp<HandsComponent>(mob, out var hands))
            return false;

        if (!Incapacitated(mob))
        {
            foreach (var item in _hands.EnumerateHeld((mob, hands)))
            {
                if (IsShield(item) > 0 && OnBlock(item, mob, damage, blocked))
                    return true;
            }
        }

        // vg13 /mob/living/carbon/human/check_shields(): the suit, whatever state its wearer is in.
        return HasComp<VgBodyComponent>(mob) && _inventory.TryGetSlotEntity(mob, "outerClothing", out var suit) &&
               IsShield(suit.Value) > 0 && OnBlock(suit.Value, mob, damage, blocked);
    }

    /// <summary>
    ///     vg13 incapacitated(): isStunned() (unconscious or dead, paralysed, stunned, knocked down) or restrained().
    /// </summary>
    public bool Incapacitated(EntityUid mob)
    {
        return _mobState.IsIncapacitated(mob) || HasComp<StunnedComponent>(mob) || HasComp<KnockedDownComponent>(mob) ||
               TryComp<VgStatusComponent>(mob, out var status) && status.SleepingUntil > _timing.CurTime ||
               TryComp<CuffableComponent>(mob, out var cuffs) && _cuffable.IsCuffed((mob, cuffs));
    }

    /// <summary>
    ///     vg13 IsShield(): 0, or the shield's blocking rating. Rolled each time it's asked for the shields that only
    ///     try some of the time.
    /// </summary>
    public int IsShield(EntityUid item)
    {
        if (!TryComp<VgShieldComponent>(item, out var shield))
            return 0;
        if (shield.WhenActive && !_toggle.IsActivated(item))
            return 0;
        if (shield.WhenWielded && !(TryComp<WieldableComponent>(item, out var wieldable) && wieldable.Wielded))
            return 0;
        if (shield.Chance < 1f && !_random.Prob(shield.Chance))
            return 0;
        return shield.Rating;
    }

    /// <summary>
    ///     vg13 /obj/item/proc/on_block(damage, blocked).
    /// </summary>
    private bool OnBlock(EntityUid item, EntityUid holder, float damage, EntityUid blocked)
    {
        // An item with an on_block() of its own.
        var ev = new VgShieldBlockEvent(holder, damage, blocked);
        RaiseLocalEvent(item, ref ev);
        if (ev.Handled)
            return ev.Blocked;

        // vg13: IsShield() < blocked.ignore_blocking.
        if (IsShield(item) < (CompOrNull<VgIgnoreBlockingComponent>(blocked)?.Level ?? 0))
            return false;

        var chance = 50 - MathF.Round(damage / 3f);
        if (chance <= 0 || !_random.Prob(MathF.Min(chance, 100) / 100f))
            return false;

        var message = Loc.GetString("vg-shield-blocks", ("user", Identity.Entity(holder, EntityManager)),
            ("blocked", HasComp<Content.Shared.Mobs.Components.MobStateComponent>(blocked) ? Identity.Entity(blocked, EntityManager) : blocked),
            ("shield", item));
        _popup.Visible(holder, message, message, null, PopupType.MediumCaution);
        return true;
    }

    /// <summary>
    ///     vg13 /obj/item/weapon/shield/riot/attackby(): a baton on the shield bashes it, for the noise.
    /// </summary>
    private void OnInteractUsing(Entity<VgShieldComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.BatonBash || !HasComp<VgStunOnHitComponent>(args.Used))
            return;

        args.Handled = true;
        if (_net.IsClient || _timing.CurTime < ent.Comp.NextBash)
            return;

        ent.Comp.NextBash = _timing.CurTime + BashCooldown;
        var message = Loc.GetString("vg-shield-bash", ("user", Identity.Entity(args.User, EntityManager)),
            ("shield", ent.Owner), ("item", args.Used));
        _popup.Visible(args.User, message, message, null, PopupType.SmallCaution);
        _audio.PlayPvs(BashSound, args.User);
    }

    /// <summary>
    ///     vg13 /obj/item/weapon/shield/riot/buckler/on_block(): it doesn't call the parent's, so a buckler stops
    ///     nothing; a hit of more than 10 may knock it apart, out of its holder's hand.
    /// </summary>
    private void OnBucklerBlock(Entity<VgBucklerComponent> ent, ref VgShieldBlockEvent args)
    {
        args.Handled = true;
        if (args.Damage <= 10 || !_random.Prob(MathF.Min(10 * (args.Damage - 10), 75) / 100f))
            return;

        var message = Loc.GetString("vg-shield-buckler-breaks", ("shield", ent.Owner));
        _popup.Visible(ent, message, message, null, PopupType.MediumCaution);
        // vg13 drop_item(src, force_drop = 1).
        _hands.TryDrop(args.Holder, ent.Owner, checkActionBlocker: false);
    }

    /// <summary>
    ///     vg13 /obj/item/weapon/shield/energy/attack_self(): the clumsy beat themselves in the head with it half the
    ///     time (and it still switches).
    /// </summary>
    private void OnEnergyActivateAttempt(Entity<VgEnergyShieldComponent> ent, ref ItemToggleActivateAttemptEvent args)
    {
        ClumsyCheck(ent, args.User);
    }

    private void OnEnergyDeactivateAttempt(Entity<VgEnergyShieldComponent> ent, ref ItemToggleDeactivateAttemptEvent args)
    {
        ClumsyCheck(ent, args.User);
    }

    private void ClumsyCheck(EntityUid shield, EntityUid? user)
    {
        if (_net.IsClient || user is not { } mob || !_statusEffects.HasEffectComp<ClumsyGrabStatusEffectComponent>(mob) || !_random.Prob(0.5f))
            return;

        _popup.Self(mob, Loc.GetString("vg-shield-energy-clumsy", ("shield", shield)), null, PopupType.MediumCaution);
        // vg13 take_organ_damage(5).
        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = 5;
        _damageable.TryChangeDamage(mob, damage);
    }

    private void OnEnergyToggled(Entity<VgEnergyShieldComponent> ent, ref ItemToggledEvent args)
    {
        if (_net.IsClient || args.User is not { } user)
            return;

        _popup.Self(user, Loc.GetString(args.Activated ? "vg-shield-energy-on" : "vg-shield-energy-off", ("shield", ent.Owner)), null,
            PopupType.Small);
    }
}

/// <summary>
///     A vg13 item whose IsShield() can be true (<see cref="VgShieldSystem"/>).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgShieldComponent : Component
{
    /// <summary>vg13 IsShield() of 1 ordinarily: what an attack's ignore_blocking is compared with.</summary>
    [DataField] public int Rating = 1;

    /// <summary>vg13 IsShield() returning prob(n): the buckler tries a third of the time, a null rod sword a tenth.</summary>
    [DataField] public float Chance = 1f;

    /// <summary>vg13 IsShield() returning active: energy shields and swords only while on.</summary>
    [DataField] public bool WhenActive;

    /// <summary>vg13 IsShield() returning wielded: the double-bladed sword.</summary>
    [DataField] public bool WhenWielded;

    /// <summary>vg13 riot shield attackby(): a baton bashes it.</summary>
    [DataField] public bool BatonBash;

    [ViewVariables] public TimeSpan NextBash;
}

/// <summary>
///     vg13 /obj/item/weapon/shield/energy: its messages, and the clumsy hurting themselves switching it.
/// </summary>
[RegisterComponent]
public sealed partial class VgEnergyShieldComponent : Component;

/// <summary>
///     vg13 /obj/item/weapon/shield/riot/buckler's on_block().
/// </summary>
[RegisterComponent]
public sealed partial class VgBucklerComponent : Component;

/// <summary>
///     vg13 ignore_blocking on what's coming at a shield (IGNORE_SOME_SHIELDS is 1: the flash, the bolas).
/// </summary>
[RegisterComponent]
public sealed partial class VgIgnoreBlockingComponent : Component
{
    [DataField] public int Level = 1;
}

/// <summary>
///     vg13 hypospray attack(): <c>if(C.check_shields(0, src)) return</c> before it injects anyone.
/// </summary>
[RegisterComponent]
public sealed partial class VgShieldCheckedComponent : Component;

/// <summary>
///     Raised on a shield asked to block, for an item with a vg13 on_block() of its own. Unhandled, it blocks the
///     ordinary way.
/// </summary>
[ByRefEvent]
public record struct VgShieldBlockEvent(EntityUid Holder, float Damage, EntityUid Attacker)
{
    public bool Handled;
    public bool Blocked;
}
