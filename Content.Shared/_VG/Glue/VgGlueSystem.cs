using Content.Shared._VG.Buckle;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry;
using Content.Shared.Clothing.Components;
using Content.Shared.EntityEffects;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Glue;

/// <summary>
///     vg13 glue (clown_items.dm; the user, 2026-12-08: it replaces SS14's): glue_act() and unglue() on objects. A
///     glued item can't be let go of once it's in a hand (cant_drop), glued clothing can't be taken off once it's on
///     (canremove), nobody gets out of a glued bed or chair. Temporary glue wears off, and washes off; superglue
///     doesn't.
/// </summary>
public sealed class VgGlueSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private Content.Shared._VG.Clothing.VgClothingSystem _clothing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgGluedComponent, ContainerGettingRemovedAttemptEvent>(OnRemoveAttempt);
        SubscribeLocalEvent<VgGluedComponent, ContainerGettingInsertedAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<VgGluedComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<VgGluedComponent, ExaminedEvent>(OnGluedExamined);
        SubscribeLocalEvent<VgGluedComponent, UnstrapAttemptEvent>(OnUnstrapAttempt);
        SubscribeLocalEvent<VgGluedComponent, ReactionEntityEvent>(OnGluedReaction);

        SubscribeLocalEvent<VgGlueBottleComponent, AfterInteractEvent>(OnBottleAfterInteract);
        SubscribeLocalEvent<VgGlueBottleComponent, ExaminedEvent>(OnBottleExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgGluedComponent>();
        while (query.MoveNext(out var uid, out var glued))
        {
            if (glued.State == VgGlueState.Temp && glued.Until <= now)
                Unglue(uid);
        }
    }

    #region glue_act() and unglue()

    /// <summary>vg13 current_glue_state.</summary>
    public VgGlueState State(EntityUid uid)
    {
        return CompOrNull<VgGluedComponent>(uid)?.State ?? VgGlueState.None;
    }

    /// <summary>
    ///     vg13 glue_act(stick_time, glue_state): superglue for good, anything else for <paramref name="stickTime"/>
    ///     from now (a later coat of temporary glue keeps it stuck that much longer; nothing loosens superglue).
    ///     Server only.
    /// </summary>
    public void GlueAct(EntityUid uid, TimeSpan stickTime, VgGlueState state)
    {
        if (_net.IsClient || state == VgGlueState.None || TerminatingOrDeleted(uid))
            return;

        // vg13 /obj/item/glue_act() and the clothing's: cant_drop or canremove is set either way, and superglue stays.
        if (TryComp<VgGluedComponent>(uid, out var glued) && glued.State == VgGlueState.Perma && HasComp<ItemComponent>(uid))
            return;

        glued = EnsureComp<VgGluedComponent>(uid);
        glued.State = state;
        glued.Until = state == VgGlueState.Temp ? _timing.CurTime + stickTime : null;
        Dirty(uid, glued);
    }

    /// <summary>
    ///     vg13 unglue(): temporary glue comes off. Returns whether it did. Server only.
    /// </summary>
    public bool Unglue(EntityUid uid)
    {
        if (_net.IsClient || !TryComp<VgGluedComponent>(uid, out var glued) || glued.State != VgGlueState.Temp)
            return false;

        RemComp<VgGluedComponent>(uid);
        return true;
    }

    /// <summary>vg13 /obj/clean_act(): water or anything stronger takes temporary glue off.</summary>
    private void OnGluedReaction(Entity<VgGluedComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && args.Reagent.ID is "Water" or "SpaceCleaner" or "Bleach")
            Unglue(ent);
    }

    /// <summary>vg13 clean_act() on what lies on a tile that's washed.</summary>
    public void CleanTile(EntityUid grid, Vector2i tile)
    {
        var lookup = EntityManager.System<EntityLookupSystem>();
        foreach (var uid in lookup.GetLocalEntitiesIntersecting(grid, tile, 0f))
        {
            if (HasComp<VgGlueDecalComponent>(uid))
                QueueDel(uid);
            else
                Unglue(uid);
        }
    }

    #endregion

    #region cant_drop and canremove

    /// <summary>SS14's tools, belts, packs, IDs and headsets go in clothing slots too; these are the slots clothes go in.</summary>
    private const SlotFlags Worn = SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.MASK | SlotFlags.OUTERCLOTHING |
                                   SlotFlags.INNERCLOTHING | SlotFlags.NECK | SlotFlags.GLOVES | SlotFlags.FEET | SlotFlags.LEGS;

    /// <summary>
    ///     vg13 /obj/item/clothing: something worn as clothes. For the ears, what vg13 has clothing numbers for
    ///     (earmuffs, not a headset, which is a radio).
    /// </summary>
    public bool IsClothing(EntityUid item)
    {
        if (!TryComp<ClothingComponent>(item, out var clothing))
            return false;

        return (clothing.Slots & Worn) != 0 || (clothing.Slots & SlotFlags.EARS) != 0 && _clothing.Get(item) != null;
    }

    /// <summary>vg13 cant_drop: a glued item that isn't clothing, in a hand.</summary>
    public bool StuckInHand(EntityUid item, out EntityUid holder)
    {
        holder = default;
        if (!HasComp<VgGluedComponent>(item) || IsClothing(item) ||
            !_container.TryGetContainingContainer((item, null, null), out var container) || !_hands.IsHolding(container.Owner, item))
        {
            return false;
        }

        holder = container.Owner;
        return true;
    }

    /// <summary>vg13 canremove = FALSE: glued clothing, worn.</summary>
    public bool StuckOn(EntityUid item)
    {
        return HasComp<VgGluedComponent>(item) && IsClothing(item) &&
               _container.TryGetContainingContainer((item, null, null), out var container) &&
               HasComp<InventoryComponent>(container.Owner) && !_hands.IsHolding(container.Owner, item);
    }

    private void OnRemoveAttempt(Entity<VgGluedComponent> ent, ref ContainerGettingRemovedAttemptEvent args)
    {
        // The server's state for the container still has to apply on the client.
        if (_timing.ApplyingState)
            return;

        if (StuckInHand(ent, out _) || StuckOn(ent))
            args.Cancel();
    }

    /// <summary>
    ///     vg13 mob_can_equip() ("It's stuck to your hands!") and can_be_inserted() ("You can't let go of the X!"): what
    ///     the holder is told when they try to put a stuck item somewhere else.
    /// </summary>
    private void OnInsertAttempt(Entity<VgGluedComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (_timing.ApplyingState || !StuckInHand(ent, out var holder))
            return;

        args.Cancel();
        if (_net.IsClient || _timing.CurTime < ent.Comp.NextMessage)
            return;

        ent.Comp.NextMessage = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        string message;
        if (args.Container.Owner != holder)
        {
            // vg13 can_be_inserted().
            message = Loc.GetString("vg-glue-cant-let-go", ("item", ent.Owner));
        }
        else if (TryComp<HandsComponent>(holder, out var hands) && _hands.TryGetHand((holder, hands), args.Container.ID, out _))
        {
            // vg13 put_in_hand_check(): into the other hand.
            _hands.IsHolding((holder, hands), ent, out var inHand);
            var right = inHand != null && _hands.TryGetHand((holder, hands), inHand, out var hand) && hand.Value.Location == HandLocation.Right;
            message = Loc.GetString("vg-glue-cant-pry", ("item", ent.Owner), ("hand", right ? "right" : "left"));
        }
        else
        {
            // vg13 mob_can_equip().
            message = Loc.GetString("vg-glue-stuck-hands");
        }

        _popup.Self(holder, message, null, PopupType.SmallCaution);
    }

    /// <summary>vg13 equipped(): "The X sticks to your hand!"</summary>
    private void OnPickedUp(Entity<VgGluedComponent> ent, ref GotEquippedHandEvent args)
    {
        if (_net.IsClient || _timing.ApplyingState || IsClothing(ent))
            return;

        _popup.Self(args.User, Loc.GetString("vg-glue-sticks", ("item", ent.Owner)), null, PopupType.Small);
    }

    private void OnGluedExamined(Entity<VgGluedComponent> ent, ref ExaminedEvent args)
    {
        if (StuckInHand(ent, out var holder) && holder == args.Examiner)
            args.PushMarkup(Loc.GetString("vg-glue-examine-stuck"));
    }

    /// <summary>
    ///     vg13 throw_item(): "It's stuck to your hand!" Returns whether the throw is off.
    /// </summary>
    public bool StuckThrow(EntityUid thrower, EntityUid item)
    {
        if (!StuckInHand(item, out var holder) || holder != thrower)
            return false;

        if (_net.IsServer)
            _popup.Self(thrower, Loc.GetString("vg-glue-stuck-throw"), null, PopupType.SmallCaution);
        return true;
    }

    /// <summary>vg13 /obj/structure/bed/unlock_atom(): nobody comes off a glued bed.</summary>
    private void OnUnstrapAttempt(Entity<VgGluedComponent> ent, ref UnstrapAttemptEvent args)
    {
        args.Cancelled = true;
    }

    #endregion

    #region The bottles

    /// <summary>
    ///     vg13 /obj/item/weapon/glue/afterattack().
    /// </summary>
    private void OnBottleAfterInteract(Entity<VgGlueBottleComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        var user = args.User;
        if (ent.Comp.Uses <= 0)
        {
            _popup.Self(user, Loc.GetString("vg-glue-empty"), null, PopupType.SmallCaution);
            return;
        }

        // vg13 allowed_glue_types: items, and beds and chairs.
        var isItem = HasComp<ItemComponent>(target);
        if (!isItem && !HasComp<VgBedComponent>(target))
        {
            _popup.Self(user, Loc.GetString("vg-glue-waste"), null, PopupType.SmallCaution);
            return;
        }

        if (HasComp<StackComponent>(target))
        {
            _popup.Self(user, Loc.GetString("vg-glue-stack", ("bottle", ent.Owner), ("target", target)), null, PopupType.SmallCaution);
            return;
        }

        if (isItem)
        {
            if (State(target) != VgGlueState.None)
            {
                _popup.Self(user, Loc.GetString("vg-glue-already"), null, PopupType.SmallCaution);
                return;
            }

            // vg13 abstract items: grabs, off-hands.
            if (HasComp<VgGrabItemComponent>(target) || HasComp<VirtualItemComponent>(target))
                return;
        }

        _popup.Self(user, Loc.GetString("vg-glue-applied", ("target", target)), null, PopupType.Small);
        ent.Comp.Uses--;
        Dirty(ent);
        UpdateBottle(ent);
        GlueAct(target, ent.Comp.Duration, ent.Comp.State);
    }

    /// <summary>vg13 update_icon(): the school glue bottle empties (and is named for it).</summary>
    private void UpdateBottle(Entity<VgGlueBottleComponent> ent)
    {
        _appearance.SetData(ent, VgGlueBottleVisuals.Empty, ent.Comp.Uses <= 0);
        if (ent.Comp.Uses <= 0 && ent.Comp.EmptyName is { } name)
            _meta.SetEntityName(ent, Loc.GetString(name));
    }

    private void OnBottleExamined(Entity<VgGlueBottleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (ent.Comp.Label)
            args.PushMarkup(Loc.GetString("vg-glue-label"));
        if (ent.Comp.ShowUses)
        {
            args.PushMarkup(ent.Comp.Uses > 0
                ? Loc.GetString("vg-glue-uses", ("uses", ent.Comp.Uses))
                : Loc.GetString("vg-glue-uses-empty"));
        }
    }

    #endregion

    /// <summary>
    ///     vg13 /datum/reagent/glue reaction_mob() and reaction_obj(): what a carbon holds and wears, or the object
    ///     itself, is glued for the reagent's minute.
    /// </summary>
    public void Splash(EntityUid target, TimeSpan duration)
    {
        if (TryComp<HandsComponent>(target, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((target, hands)))
            {
                if (!HasComp<VgGrabItemComponent>(held) && !HasComp<VirtualItemComponent>(held))
                    GlueAct(held, duration, VgGlueState.Temp);
            }

            if (!_inventory.TryGetContainerSlotEnumerator(target, out var slots))
                return;

            while (slots.NextItem(out var worn))
            {
                if (IsClothing(worn))
                    GlueAct(worn, duration, VgGlueState.Temp);
            }

            return;
        }

        if (HasComp<ItemComponent>(target) || HasComp<VgBedComponent>(target))
            GlueAct(target, duration, VgGlueState.Temp);
    }
}

/// <summary>vg13 GLUE_STATE_NONE, GLUE_STATE_TEMP and GLUE_STATE_PERMA.</summary>
[Serializable, NetSerializable]
public enum VgGlueState : byte
{
    None,
    Temp,
    Perma,
}

/// <summary>
///     Something with vg13 glue on it (<see cref="VgGlueSystem"/>).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgGluedComponent : Component
{
    [DataField, AutoNetworkedField]
    public VgGlueState State = VgGlueState.Perma;

    /// <summary>When temporary glue lets go.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan? Until;

    [ViewVariables]
    public TimeSpan NextMessage;
}

/// <summary>
///     vg13 /obj/item/weapon/glue: a bottle of superglue (one use, for good) or school glue (four, three minutes).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgGlueBottleComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Uses = 1;

    /// <summary>vg13 glue_duration; nothing for superglue.</summary>
    [DataField]
    public TimeSpan Duration;

    /// <summary>vg13 glue_state_to_set.</summary>
    [DataField]
    public VgGlueState State = VgGlueState.Perma;

    /// <summary>vg13: the superglue's label, read from next to it.</summary>
    [DataField]
    public bool Label = true;

    /// <summary>vg13 school glue: "It looks like it has about 4 use(s) left."</summary>
    [DataField]
    public bool ShowUses;

    /// <summary>vg13 school glue: "empty school glue bottle".</summary>
    [DataField]
    public LocId? EmptyName;
}

[Serializable, NetSerializable]
public enum VgGlueBottleVisuals : byte
{
    Empty,
}

/// <summary>
///     vg13 /obj/effect/decal/cleanable/glue: "The floor is sticky!"
/// </summary>
[RegisterComponent]
public sealed partial class VgGlueDecalComponent : Component;

/// <summary>
///     vg13 glue reaction_mob() and reaction_obj().
/// </summary>
public sealed partial class VgGlueTouch : EntityEffectBase<VgGlueTouch>
{
    /// <summary>vg13 glue_duration: a minute.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(1);

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

public sealed class VgGlueTouchSystem : EntityEffectSystem<TransformComponent, VgGlueTouch>
{
    [Dependency] private VgGlueSystem _glue = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgGlueTouch> args)
    {
        _glue.Splash(entity.Owner, args.Effect.Duration);
    }
}
