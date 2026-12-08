using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Popups;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Tag;
using Content.Shared.Vehicle.Components;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13's janitorial gear around the mop: the mop bucket (mop_bucket.dm) and the janicart (janicart.dm).
/// </summary>
public sealed class VgJanitorSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private VgCleanableSystem _cleanable = default!;
    [Dependency] private VgFloorSystem _floor = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<TagPrototype> TrashBagTag = "TrashBag";

    /// <summary>
    ///     vg13 LUBES (cherry lube isn't ported).
    /// </summary>
    private static readonly string[] Lubes = { "SpaceLube" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWheelLockComponent, InteractHandEvent>(OnWheelLockHand, before: [typeof(SharedBuckleSystem)]);
        SubscribeLocalEvent<VgWheelLockComponent, ComponentStartup>(OnWheelLockStartup);

        SubscribeLocalEvent<VgJanicartComponent, MapInitEvent>(OnJanicartInit);
        SubscribeLocalEvent<VgJanicartComponent, InteractUsingEvent>(OnJanicartInteractUsing);
        SubscribeLocalEvent<VgJanicartComponent, InteractHandEvent>(OnJanicartHand, before: [typeof(SharedBuckleSystem)]);
        SubscribeLocalEvent<VgJanicartComponent, GetVerbsEvent<AlternativeVerb>>(OnJanicartVerbs);
        SubscribeLocalEvent<VgJanicartComponent, ExaminedEvent>(OnJanicartExamined);
        SubscribeLocalEvent<VgJanicartComponent, MoveEvent>(OnJanicartMove);
    }

    #region Mop

    /// <summary>
    ///     vg13 mop_act() on a mop bucket or janicart: the mop is wetted from it.
    /// </summary>
    public void WetMop(EntityUid user, Entity<AbsorbentComponent> mop, Entity<VgMopRefillComponent> source)
    {
        if (!_solutions.TryGetSolution(mop.Owner, mop.Comp.SolutionName, out var mopSoln, out var mopSolution) ||
            !_solutions.TryGetSolution(source.Owner, source.Comp.Solution, out var soln, out var solution))
        {
            return;
        }

        var name = SourceName(source);
        if (solution.Volume < source.Comp.MinVolume)
        {
            if (!source.Comp.WarnWhenLow)
                Self(user, Loc.GetString(source.Comp.EmptyMessage, ("mop", Name(mop)), ("source", name)));
        }
        else
        {
            var amount = source.Comp.Amount;
            if (source.Comp.FillTo is { } fillTo)
            {
                // vg13: a mop already holding that much takes nothing.
                if (mopSolution.Volume >= fillTo)
                    return;
                amount = fillTo - mopSolution.Volume;
            }

            amount = FixedPoint2.Min(amount, mopSolution.AvailableVolume);
            var moved = _solutions.SplitSolution(soln.Value, amount);
            _solutions.TryAddSolution(mopSoln.Value, moved);
            Self(user, Loc.GetString(source.Comp.WetMessage, ("mop", Name(mop)), ("source", name)));

            if (source.Comp.Sound is { } sound && _timing.CurTime >= source.Comp.LastSound + source.Comp.SoundCooldown)
            {
                source.Comp.LastSound = _timing.CurTime;
                _audio.PlayPvs(sound, source);
            }
        }

        if (source.Comp.WarnWhenLow && solution.Volume < 1)
            Self(user, Loc.GetString(source.Comp.EmptyMessage, ("mop", Name(mop)), ("source", name)));
    }

    private string SourceName(EntityUid uid)
    {
        return TryComp<VgJanicartComponent>(uid, out var cart) ? Loc.GetString(cart.Nick) : Name(uid);
    }

    private void Self(EntityUid user, string message)
    {
        _vgPopup.Self(user, VgHtml.ToMarkup(message), null);
    }

    #endregion

    #region Mop bucket

    private void OnWheelLockStartup(Entity<VgWheelLockComponent> ent, ref ComponentStartup args)
    {
        _appearance.SetData(ent, VgWheelLockVisuals.Locked, Transform(ent).Anchored);
    }

    /// <summary>
    ///     vg13 mop bucket attack_hand(): "X locks the mop bucket's wheels!", or unlocks them.
    /// </summary>
    private void OnWheelLockHand(Entity<VgWheelLockComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ToggleWheels(ent, args.User);
    }

    public void ToggleWheels(Entity<VgWheelLockComponent> ent, EntityUid user)
    {
        var xform = Transform(ent);
        bool locked;
        if (xform.Anchored)
        {
            _transform.Unanchor(ent, xform);
            locked = false;
        }
        else
        {
            locked = _transform.AnchorEntity((ent, xform));
            if (!locked)
                return;
        }

        _appearance.SetData(ent, VgWheelLockVisuals.Locked, locked);
        var message = Loc.GetString(locked ? ent.Comp.LockMessage : ent.Comp.UnlockMessage,
            ("user", VgHtml.Escape(Name(user))), ("target", VgHtml.Escape(Name(ent))));
        _vgPopup.Visible(ent, VgHtml.ToMarkup(message), null, null);
    }

    #endregion

    #region Janicart

    private void OnJanicartInit(Entity<VgJanicartComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, VgJanicartComponent.BagContainer);
        UpdateLook(ent);

        // vg13 set_keys(): its key, on its tile.
        var xform = Transform(ent);
        if (ent.Comp.Key is { } key && !_container.IsEntityInContainer(ent) && xform.ParentUid.IsValid())
            Spawn(key, xform.Coordinates);
    }

    private void UpdateLook(Entity<VgJanicartComponent> ent)
    {
        var look = !ent.Comp.Upgraded ? VgJanicartLook.Plain
            : ent.Comp.CleanMode == VgJanicleanMode.None ? VgJanicartLook.UpgradedOff
            : VgJanicartLook.Upgraded;
        _appearance.SetData(ent, VgJanicartVisuals.Look, look);
    }

    private void OnJanicartInteractUsing(Entity<VgJanicartComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var nick = Loc.GetString(ent.Comp.Nick);
        if (HasComp<VgJanicartUpgradeComponent>(args.Used) && !ent.Comp.Upgraded)
        {
            args.Handled = true;
            QueueDel(args.Used);
            Upgrade(ent);
            Self(args.User, Loc.GetString("vg-janicart-upgrade", ("nick", nick)));
            return;
        }

        if (!_tag.HasTag(args.Used, TrashBagTag))
            return;

        args.Handled = true;
        var slot = _container.EnsureContainer<ContainerSlot>(ent, VgJanicartComponent.BagContainer);
        if (slot.ContainedEntity != null)
        {
            Self(args.User, Loc.GetString("vg-janicart-bag-full", ("bag", Name(args.Used)), ("nick", nick)));
            return;
        }

        if (_container.Insert(args.Used, slot))
            Self(args.User, Loc.GetString("vg-janicart-bag-hook", ("bag", Name(args.Used)), ("nick", nick)));
    }

    public void Upgrade(Entity<VgJanicartComponent> ent)
    {
        ent.Comp.Upgraded = true;
        _meta.SetEntityName(ent, Loc.GetString(ent.Comp.UpgradedName, ("name", Name(ent))));
        UpdateLook(ent);
    }

    /// <summary>
    ///     vg13 attack_hand(): anyone but its driver takes the trash bag off it first.
    /// </summary>
    private void OnJanicartHand(Entity<VgJanicartComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || CompOrNull<VehicleComponent>(ent)?.Operator == args.User || Bag(ent) == null)
            return;

        args.Handled = true;
        RemoveBag(ent, args.User);
    }

    public EntityUid? Bag(EntityUid cart)
    {
        return _container.TryGetContainer(cart, VgJanicartComponent.BagContainer, out var c) && c is ContainerSlot slot
            ? slot.ContainedEntity
            : null;
    }

    public void RemoveBag(Entity<VgJanicartComponent> ent, EntityUid user)
    {
        if (Bag(ent) is not { } bag)
            return;

        _container.TryRemoveFromContainer(bag);
        _hands.PickupOrDrop(user, bag);
    }

    private void OnJanicartVerbs(Entity<VgJanicartComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        if (Bag(ent) != null)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("vg-janicart-verb-remove-bag"),
                Act = () => RemoveBag(ent, user),
                Priority = 1,
            });
        }

        if (ent.Comp.Upgraded)
        {
            args.Verbs.Add(new AlternativeVerb
            {
                Text = Loc.GetString("vg-janicart-verb-clean-mode"),
                Act = () => ToggleCleanMode(ent, user),
            });
        }
    }

    /// <summary>
    ///     vg13 toggle_cleanmode(): everything, nothing, everything but floor art.
    /// </summary>
    public void ToggleCleanMode(Entity<VgJanicartComponent> ent, EntityUid user)
    {
        if (!ent.Comp.Upgraded)
            return;

        ent.Comp.CleanMode = (VgJanicleanMode) (((int) ent.Comp.CleanMode + 1) % 3);
        UpdateLook(ent);
        var what = Loc.GetString($"vg-janicart-mode-{ent.Comp.CleanMode.ToString().ToLowerInvariant()}");
        Self(user, Loc.GetString("vg-janicart-mode", ("cart", Name(ent)), ("what", what)));
    }

    private void OnJanicartExamined(Entity<VgJanicartComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && TryComp<VgMopRefillComponent>(ent, out var refill) &&
            _solutions.TryGetSolution(ent.Owner, refill.Solution, out _, out var solution))
        {
            foreach (var lube in Lubes)
            {
                if (solution.ContainsPrototype(lube))
                {
                    args.PushMarkup(Loc.GetString("vg-janicart-examine-lube"));
                    break;
                }
            }
        }

        if (Bag(ent) is { } bag)
            args.PushMarkup(Loc.GetString("vg-janicart-examine-bag", ("bag", Name(bag)), ("nick", Loc.GetString(ent.Comp.Nick))));
    }

    /// <summary>
    ///     vg13 janicart Move(): upgraded and not switched off, it cleans the tile it drives onto: the messes, the
    ///     items on it, and anyone lying there (their hat, suit or uniform, shoes and face).
    /// </summary>
    private void OnJanicartMove(Entity<VgJanicartComponent> ent, ref MoveEvent args)
    {
        if (!ent.Comp.Upgraded || ent.Comp.CleanMode == VgJanicleanMode.None || _timing.ApplyingState ||
            args.NewPosition.EntityId != args.OldPosition.EntityId && !args.NewPosition.IsValid(EntityManager) ||
            !_floor.TryFloor(args.NewPosition, out var tile))
        {
            return;
        }

        if (_floor.TryFloor(args.OldPosition, out var old) && old.Value.GridIndices == tile.Value.GridIndices &&
            old.Value.GridUid == tile.Value.GridUid)
        {
            return;
        }

        CleanTile(ent, tile.Value);
    }

    public void CleanTile(EntityUid cart, Robust.Shared.Map.TileRef tile)
    {
        _cleanable.Clean(_floor.Center(tile));

        foreach (var uid in _floor.OnTile(tile))
        {
            if (uid == cart)
                continue;

            if (HasComp<ItemComponent>(uid))
            {
                CleanThing(uid);
                continue;
            }

            if (!HasComp<MobStateComponent>(uid) || !HasComp<InventoryComponent>(uid) || !_standing.IsDown(uid))
                continue;

            if (_inventory.TryGetSlotEntity(uid, "head", out var head))
                CleanThing(head.Value);
            if (_inventory.TryGetSlotEntity(uid, "outerClothing", out var suit))
                CleanThing(suit.Value);
            else if (_inventory.TryGetSlotEntity(uid, "jumpsuit", out var uniform))
                CleanThing(uniform.Value);
            if (_inventory.TryGetSlotEntity(uid, "shoes", out var shoes))
                CleanThing(shoes.Value);
            CleanThing(uid);
            _vgPopup.Self(uid, VgHtml.ToMarkup(Loc.GetString("vg-janicart-cleans-face", ("cart", VgHtml.Escape(Name(cart))))),
                null, PopupType.SmallCaution);
        }
    }

    /// <summary>
    ///     vg13 clean_act(CLEANLINESS_SPACECLEANER): blood comes off.
    /// </summary>
    private void CleanThing(EntityUid uid)
    {
        RemComp<VgBloodStainedComponent>(uid);
        RemComp<VgTrackBloodComponent>(uid);
    }

    #endregion
}
