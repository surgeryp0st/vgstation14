using Content.Shared._VG.Buckle;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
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
using Content.Shared.Tag;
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
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TagSystem _tag = default!;

    /// <summary>vg13 /datum/reagent/glue (SS14's space glue), and its glue_duration.</summary>
    public const string GlueReagent = "SpaceGlue";
    public static readonly TimeSpan GlueReagentDuration = TimeSpan.FromMinutes(1);

    private static readonly ProtoId<TagPrototype> SoapTag = "Soap";

    /// <summary>
    ///     vg13 reagents whose reaction_obj() and reaction_mob() call clean_act(): water and holy water
    ///     (CLEANLINESS_WATER), space cleaner, bleach.
    /// </summary>
    public static bool Cleans(string reagent)
    {
        return reagent is "Water" or "Holywater" or "SpaceCleaner" or "Bleach";
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgGluedComponent, ContainerGettingRemovedAttemptEvent>(OnRemoveAttempt);
        SubscribeLocalEvent<VgGluedComponent, ContainerGettingInsertedAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<VgGluedComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<VgGluedComponent, ExaminedEvent>(OnGluedExamined);
        SubscribeLocalEvent<VgGluedComponent, UnstrapAttemptEvent>(OnUnstrapAttempt);
        SubscribeLocalEvent<VgGluedComponent, ReactionEntityEvent>(OnGluedReaction);
        SubscribeLocalEvent<VgGluedComponent, InteractUsingEvent>(OnGluedInteractUsing);
        // vg13 reaction_obj() and reaction_mob() reach every object and carbon, whatever SS14 makes Reactive.
        SubscribeLocalEvent<ItemComponent, ReactionEntityEvent>(OnItemReaction);
        SubscribeLocalEvent<VgBedComponent, ReactionEntityEvent>(OnBedReaction);
        SubscribeLocalEvent<HandsComponent, ReactionEntityEvent>(OnMobReaction);
        SubscribeLocalEvent<HandsComponent, InteractUsingEvent>(OnMobInteractUsing);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _vgType.Clear());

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
        if (args.Method == ReactionMethod.Touch && Cleans(args.Reagent.ID))
            Unglue(ent);
    }

    /// <summary>
    ///     vg13 /mob/living/carbon/human/clean_act(): what the mob holds and the clothes it wears are cleaned with it.
    ///     Returns whether any glue came off. Server only.
    /// </summary>
    public bool CleanMob(EntityUid mob)
    {
        var any = false;
        if (TryComp<HandsComponent>(mob, out var hands))
        {
            foreach (var held in new List<EntityUid>(_hands.EnumerateHeld((mob, hands))))
            {
                any |= Unglue(held);
            }
        }

        if (!_inventory.TryGetContainerSlotEnumerator(mob, out var slots))
            return any;

        while (slots.NextItem(out var worn))
        {
            if (IsClothing(worn))
                any |= Unglue(worn);
        }

        return any;
    }

    /// <summary>
    ///     A liquid reaching a tile. vg13 water's reaction_turf() takes the glue off the floor, and bleach's cleans
    ///     everything lying there too (<paramref name="objects"/>).
    /// </summary>
    public void CleanTile(EntityUid grid, Vector2i tile, bool objects = false)
    {
        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(grid, tile, 0f))
        {
            if (HasComp<VgGlueDecalComponent>(uid))
                QueueDel(uid);
            else if (objects)
                Unglue(uid);
        }
    }

    /// <summary>
    ///     vg13 chemical puffs (sprays, extinguishers) react with every atom on the turfs they cross; SS14's vapor
    ///     only with what it bumps into. This is the glue and the cleaning for the items and beds lying on the tile.
    /// </summary>
    public void VaporTile(EntityUid grid, Vector2i tile, Solution solution)
    {
        if (_net.IsClient)
            return;

        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(grid, tile, 0f))
        {
            if (!HasComp<ItemComponent>(uid) && !HasComp<VgBedComponent>(uid))
                continue;

            foreach (var reagent in solution.Contents)
            {
                if (reagent.Quantity <= 0)
                    continue;

                if (reagent.Reagent.Prototype == GlueReagent)
                    GlueObject(uid);
                else if (Cleans(reagent.Reagent.Prototype))
                    Unglue(uid);
            }
        }
    }

    /// <summary>
    ///     vg13 soap afterattack(): "You clean the X." and clean_act(CLEANLINESS_SPACECLEANER). The rest of what soap
    ///     does to a thing is SS14's.
    /// </summary>
    private void OnGluedInteractUsing(Entity<VgGluedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.State != VgGlueState.Temp || !_tag.HasTag(args.Used, SoapTag))
            return;

        args.Handled = true;
        if (_net.IsClient)
            return;

        _popup.Self(args.User, Loc.GetString("vg-soap-clean", ("target", ent.Owner)), null, PopupType.Small);
        Unglue(ent);
    }

    /// <summary>vg13 soap on someone: clean_act() on them, so on what they hold and wear.</summary>
    private void OnMobInteractUsing(Entity<HandsComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || _net.IsClient || !_tag.HasTag(args.Used, SoapTag) || !CleanMob(ent))
            return;

        args.Handled = true;
        _popup.Self(args.User, Loc.GetString("vg-soap-clean", ("target", ent.Owner)), null, PopupType.Small);
    }

    #endregion

    #region The reagent

    /// <summary>vg13 /datum/reagent/glue/reaction_obj().</summary>
    private void GlueObject(EntityUid uid)
    {
        // vg13 abstract items: grabs, off-hands.
        if (HasComp<VgGrabItemComponent>(uid) || HasComp<VirtualItemComponent>(uid))
            return;

        GlueAct(uid, GlueReagentDuration, VgGlueState.Temp);
    }

    private void OnItemReaction(Entity<ItemComponent> ent, ref ReactionEntityEvent args)
    {
        // vg13 reaction_obj() of the other reagents (paint, acetone).
        var ev = new VgItemReactionEvent(args.Method, args.ReagentQuantity, args.Reagent);
        RaiseLocalEvent(ent, ref ev);

        if (args.Method == ReactionMethod.Touch && args.Reagent.ID == GlueReagent)
            GlueObject(ent);
    }

    private void OnBedReaction(Entity<VgBedComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method == ReactionMethod.Touch && args.Reagent.ID == GlueReagent)
            GlueObject(ent);
    }

    /// <summary>
    ///     vg13 /datum/reagent/glue/reaction_mob(): what a carbon holds, and the clothes it wears, are glued. Water and
    ///     the cleaners on a mob: /mob/living/carbon/human/clean_act().
    /// </summary>
    private void OnMobReaction(Entity<HandsComponent> ent, ref ReactionEntityEvent args)
    {
        if (args.Method != ReactionMethod.Touch || _net.IsClient)
            return;

        if (Cleans(args.Reagent.ID))
        {
            CleanMob(ent);
            return;
        }

        if (args.Reagent.ID != GlueReagent)
            return;

        foreach (var held in new List<EntityUid>(_hands.EnumerateHeld((ent, ent.Comp))))
        {
            GlueObject(held);
        }

        if (!_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var slots))
            return;

        while (slots.NextItem(out var worn))
        {
            if (IsClothing(worn))
                GlueObject(worn);
        }
    }

    #endregion

    #region cant_drop and canremove

    /// <summary>
    ///     For SS14 things vg13 has no type for: SS14's tools, belts, packs, IDs and headsets go in clothing slots too;
    ///     these are the slots clothes go in.
    /// </summary>
    private const SlotFlags Worn = SlotFlags.HEAD | SlotFlags.EYES | SlotFlags.MASK | SlotFlags.OUTERCLOTHING |
                                   SlotFlags.INNERCLOTHING | SlotFlags.NECK | SlotFlags.GLOVES | SlotFlags.FEET | SlotFlags.LEGS;

    private readonly Dictionary<string, bool?> _vgType = new();

    /// <summary>
    ///     Whether an entity prototype is vg13 /obj/item/clothing (true) or another vg13 item (false) by the vg13 type
    ///     it or the nearest of its parents was ported from (the vgItemTypes table); null for what vg13 doesn't have.
    /// </summary>
    private bool? VgType(string id)
    {
        if (_vgType.TryGetValue(id, out var known))
            return known;

        bool? result = null;
        if (_proto.TryIndex<VgItemTypesPrototype>("Default", out var types))
        {
            foreach (var proto in _proto.EnumerateParents<EntityPrototype>(id, true))
            {
                if (types.Clothing.Contains(proto.ID))
                    result = true;
                else if (types.Other.Contains(proto.ID))
                    result = false;
                else
                    continue;
                break;
            }
        }

        _vgType[id] = result;
        return result;
    }

    /// <summary>
    ///     vg13 /obj/item/clothing, by vg13's type: a belt, a backpack, an ID and a headset are worn but aren't
    ///     clothing (a storage item, a card, a radio), and a bucket or a pan on the head isn't either. Things vg13
    ///     doesn't have are clothing when they have vg13 clothing numbers, or go where clothes go.
    /// </summary>
    public bool IsClothing(EntityUid item)
    {
        if (MetaData(item).EntityPrototype is { } proto && VgType(proto.ID) is { } known)
            return known;

        if (!TryComp<ClothingComponent>(item, out var clothing))
            return false;

        return _clothing.Get(item) != null || (clothing.Slots & Worn) != 0;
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
///     Which ported entities are vg13 /obj/item/clothing and which are other vg13 items (generated by
///     Tools/_VG/items/gen_item_types.py from the item table).
/// </summary>
[Prototype]
public sealed partial class VgItemTypesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public HashSet<EntProtoId> Clothing = new();

    [DataField]
    public HashSet<EntProtoId> Other = new();
}

/// <summary>
///     vg13 reaction_obj() on an item, for systems other than glue's (which holds the item subscription to
///     <see cref="ReactionEntityEvent"/>).
/// </summary>
[ByRefEvent]
public readonly record struct VgItemReactionEvent(ReactionMethod Method, Content.Shared.Chemistry.Reagent.ReagentQuantity ReagentQuantity, Content.Shared.Chemistry.Reagent.ReagentPrototype Reagent);
