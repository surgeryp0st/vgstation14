using Content.Server.Damage.Components;
using Content.Shared._VG.Armor;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Combat;

/// <summary>
///     vg13 hitby(): what being hit by a thrown thing does. A mob (/mob/living/hitby(), living_defense.dm) takes the
///     thing's throwforce times a fifth of the throw's speed, on a zone picked around the chest, through melee armor.
///     A closed door (/obj/machinery/door/hitby()) opens for a thrown item that carries access to it, and buzzes at one
///     that doesn't; a windoor that stays shut, a window and a grille take the throwforce (a thrown mob counts 40, 10
///     and 10).
/// </summary>
public sealed partial class VgThrowHitSystem : EntitySystem
{
    [Dependency] private VgTileMovementSystem _tile = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>vg13 /atom throw_impact_sound, at volume 80.</summary>
    private static readonly SoundSpecifier ImpactSound = new SoundPathSpecifier("/Audio/_VG/Hallucination/genhit2.ogg",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.8f)).WithVariation(0.1f));

    private static readonly SoundSpecifier GlassHitSound = new SoundPathSpecifier("/Audio/_VG/Effects/Glasshit.ogg",
        AudioParams.Default.WithVariation(0.1f));

    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateComponent, VgThrowImpactEvent>(OnMobHit);
        SubscribeLocalEvent<DoorComponent, VgThrowImpactEvent>(OnDoorHit);
        SubscribeLocalEvent<DamageableComponent, VgThrowImpactEvent>(OnStructureHit);
    }

    /// <summary>
    ///     Whether a thrown thing does vg13's throwforce rather than SS14's thrown damage: everything does, except an
    ///     SS14 item with thrown damage of its own that vg13 has no numbers for.
    /// </summary>
    public bool UsesThrowforce(EntityUid thrown)
    {
        return _tile.ThrowStats(thrown) != null || !HasComp<DamageOtherOnHitComponent>(thrown);
    }

    /// <summary>
    ///     The VG gate in DamageOtherOnHitSystem: a vg13 throw of something with vg13 throwforce does that instead.
    /// </summary>
    public bool ReplacesThrownDamage(EntityUid thrown)
    {
        return HasComp<VgThrownComponent>(thrown) && UsesThrowforce(thrown);
    }

    private float Throwforce(EntityUid thrown)
    {
        return _tile.ThrowStats(thrown)?.Force ?? 1f;
    }

    private void OnMobHit(Entity<MobStateComponent> ent, ref VgThrowImpactEvent args)
    {
        // vg13 /atom/throw_impact(): the thud of anything thrown hitting a mob.
        _audio.PlayPvs(ImpactSound, ent);

        // vg13 /mob/living/hitby(): only objects hurt; a mob thrown into another doesn't.
        if (HasComp<MobStateComponent>(args.Thrown) || !UsesThrowforce(args.Thrown))
            return;

        var amount = Throwforce(args.Thrown) * (args.Speed / 5f);
        if (amount <= 0)
            return;

        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = amount;
        _damageable.TryChangeDamage(ent.Owner, damage.WithVgAttack(VgArmorType.Melee, RanZoneChest(), absorb: true), origin: args.Thrower);
    }

    /// <summary>
    ///     vg13 ran_zone(LIMB_CHEST, 75): the chest three times in four, otherwise the head or an arm.
    /// </summary>
    private string RanZoneChest()
    {
        if (_random.Prob(0.75f))
            return "chest";

        return _random.Next(1, 10) switch
        {
            <= 3 => "head",
            <= 6 => "l_arm",
            _ => "r_arm",
        };
    }

    private void OnDoorHit(Entity<DoorComponent> ent, ref VgThrowImpactEvent args)
    {
        var item = HasComp<ItemComponent>(args.Thrown);

        // vg13 /obj/machinery/door/hitby(): a closed door that isn't moving opens for an item with access to it
        // (an ID, a PDA holding one), and denies one whose access isn't enough. One with no access does nothing.
        if (item && ent.Comp.State == DoorState.Closed && _access.FindAccessTags(args.Thrown).Count > 0 &&
            _door.TryOpen(ent, ent.Comp, args.Thrown))
        {
            return;
        }

        // vg13 /obj/machinery/door/window/hitby(): one that stays shut is hit.
        if (MetaData(ent).EntityPrototype?.ID.Contains("Windoor") != true)
            return;

        var message = VgChatFormat.Wrap("vg-throw-windoor-hit", ("item", args.Thrown));
        _popup.Visible(ent, message, message, null, PopupType.SmallCaution);
        _audio.PlayPvs(GlassHitSound, ent);
        Hurt(ent, args, mobForce: 40);
    }

    private void OnStructureHit(Entity<DamageableComponent> ent, ref VgThrowImpactEvent args)
    {
        if (HasComp<MobStateComponent>(ent) || HasComp<DoorComponent>(ent))
            return;

        // vg13 /obj/structure/window/hitby() and /obj/structure/grille/hitby().
        var window = _tag.HasTag(ent, WindowTag);
        if (!window && MetaData(ent).EntityPrototype?.ID.Contains("Grille") != true)
            return;

        var message = VgChatFormat.Wrap("vg-throw-slams", ("item", args.Thrown), ("target", ent.Owner));
        _popup.Visible(ent, message, message, null, PopupType.MediumCaution);
        Hurt(ent, args, mobForce: 10);
    }

    private void Hurt(EntityUid target, VgThrowImpactEvent args, float mobForce)
    {
        var mob = HasComp<MobStateComponent>(args.Thrown);
        if (!mob && !UsesThrowforce(args.Thrown))
            return;

        var damage = new DamageSpecifier();
        damage.DamageDict["Brute"] = mob ? mobForce : Throwforce(args.Thrown);
        _damageable.TryChangeDamage(target, damage, origin: args.Thrower);
    }
}
