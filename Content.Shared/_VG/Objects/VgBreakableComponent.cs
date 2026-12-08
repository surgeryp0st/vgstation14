using Content.Shared._VG.Combat;
using Content.Shared.Interaction;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Objects;

/// <summary>
///     vg13 breakable objects (code/game/objects/breakable.dm; the user, 2026-12-08: they replace SS14's Destructible
///     on what vg13 makes breakable): /obj's health, breakable_flags, damage_armor and damage_resist, the fragments it
///     leaves and its texts and sounds. The server's VgBreakableSystem does the breaking.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgBreakableComponent : Component
{
    /// <summary>vg13 health: at 0 the object breaks. Unset, it starts at <see cref="MaxHealth"/> (breakable_init()).</summary>
    [DataField] public float? Health;

    /// <summary>vg13 maxHealth. Unset, it's what <see cref="Health"/> starts at.</summary>
    [DataField] public float? MaxHealth;

    /// <summary>vg13 BREAKABLE_UNARMED: kicks, bites, animals.</summary>
    [DataField] public bool Unarmed = true;

    /// <summary>vg13 BREAKABLE_WEAPON: hit with an item on harm intent (and projectiles).</summary>
    [DataField] public bool Weapon = true;

    /// <summary>vg13 BREAKABLE_AS_THROWN: when it's thrown into something.</summary>
    [DataField] public bool AsThrown = true;

    /// <summary>vg13 BREAKABLE_AS_MELEE: when something is hit with it.</summary>
    [DataField] public bool AsMelee = true;

    /// <summary>vg13 BREAKABLE_MOB: when it hits, or is hit by, a mob.</summary>
    [DataField] public bool Mob = true;

    /// <summary>vg13 damage_armor: attacks of this much or less glance off.</summary>
    [DataField] public float DamageArmor;

    /// <summary>vg13 damage_resist: taken off attacks that don't glance off.</summary>
    [DataField] public float DamageResist;

    /// <summary>vg13 damage_armor as a list: per melee, bullet, laser, energy, bomb, bio, rad, in place of the one number.</summary>
    [DataField] public Dictionary<string, float>? DamageArmorBy;

    /// <summary>vg13 damage_resist as a list.</summary>
    [DataField] public Dictionary<string, float>? DamageResistBy;

    /// <summary>vg13 breakable_exclude: items (and what's made from them) that don't hit it even on harm intent.</summary>
    [DataField] public List<EntProtoId> Exclude = new();

    /// <summary>vg13 breakable_fragments.</summary>
    [DataField] public List<EntProtoId> Fragments = new();

    /// <summary>vg13 fragment_amounts: one of each unless it's as long as <see cref="Fragments"/>.</summary>
    [DataField] public List<int>? FragmentAmounts;

    /// <summary>vg13 damaged_examine_text: "It is dented."</summary>
    [DataField] public LocId? DamagedExamineText;

    /// <summary>vg13 take_hit_text: "..., denting it!"</summary>
    [DataField] public List<LocId> TakeHitText = new();

    /// <summary>vg13 take_hit_text2: "The flashlight dents!"</summary>
    [DataField] public List<LocId> TakeHitText2 = new();

    /// <summary>vg13 glances_text: "..., but it bounces off!"</summary>
    [DataField] public List<LocId> GlancesText = new();

    /// <summary>vg13 breaks_text: "The beaker shatters!"</summary>
    [DataField] public LocId? BreaksText;

    /// <summary>vg13 breaks_sound; <see cref="DamagedSound"/> if unset.</summary>
    [DataField] public SoundSpecifier? BreaksSound;

    /// <summary>vg13 damaged_sound; <see cref="GlancedSound"/> if unset.</summary>
    [DataField] public SoundSpecifier? DamagedSound;

    /// <summary>vg13 glanced_sound.</summary>
    [DataField] public SoundSpecifier? GlancedSound;
}

/// <summary>
///     The part of vg13's breaking a client has to know: that an item used on a breakable object on harm intent hits
///     it (vg13 /obj/attackby(): handle_item_attack() comes before anything else the object does with the item).
/// </summary>
public abstract class SharedVgBreakableSystem : EntitySystem
{
    [Dependency] protected SharedContainerSystem Container = default!;
    [Dependency] protected IPrototypeManager Proto = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBreakableComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<VgBreakableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ValidItemAttack(ent, args.Used, args.User))
            return;

        args.Handled = true;
        ItemAttack(ent, args.Used, args.User);
    }

    /// <summary>
    ///     vg13 valid_item_attack(): harm intent, breakable by weapons, the item isn't excluded, and the object lies on
    ///     a turf (not in your inventory).
    /// </summary>
    public bool ValidItemAttack(Entity<VgBreakableComponent> ent, EntityUid weapon, EntityUid user)
    {
        return TryComp<VgIntentComponent>(user, out var intent) && intent.Intent == VgIntent.Harm && ent.Comp.Weapon &&
               CheckWeapon(ent, weapon) && !Container.IsEntityInContainer(ent);
    }

    /// <summary>vg13 breakable_check_weapon().</summary>
    public bool CheckWeapon(Entity<VgBreakableComponent> ent, EntityUid weapon)
    {
        if (ent.Comp.Exclude.Count == 0 || MetaData(weapon).EntityPrototype is not { } proto)
            return true;

        foreach (var parent in Proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (ent.Comp.Exclude.Contains(parent.ID))
                return false;
        }

        return true;
    }

    /// <summary>vg13 handle_item_attack(), on the server.</summary>
    protected virtual void ItemAttack(Entity<VgBreakableComponent> ent, EntityUid weapon, EntityUid user)
    {
    }
}

/// <summary>vg13 bite_act(): <see cref="User"/> bit this (an object). Set <see cref="Handled"/> if it did something.</summary>
[ByRefEvent]
public record struct VgBiteObjectEvent(EntityUid User, bool Handled = false);

/// <summary>
///     vg13 throw_impact(hit_atom, speed) on the thing thrown: what it ran into, or nothing when it comes down on the
///     turf at the end of its flight.
/// </summary>
[ByRefEvent]
public readonly record struct VgThrownImpactedEvent(EntityUid? Hit, float Speed);
