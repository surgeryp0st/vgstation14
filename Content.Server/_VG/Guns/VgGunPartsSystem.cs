using Content.Server._VG.Wield;
using Content.Shared._VG.Guns;
using Content.Shared._VG.Wield;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Containers;

namespace Content.Server._VG.Guns;

/// <summary>
///     vg13 gun parts (guns/gun_parts.dm, projectile.dm attackby() and RemoveAttach(), sniper.dm scoping()): a
///     silencer screws onto a gun that takes one, divides its gunshot's volume, and keeps the shot out of everyone's
///     chat but the victim's; a telescopic sight goes on the hunting rifle and, toggled while it is wielded, widens
///     the view; the magwell kit lets a gun take the magazines it refuses. Using the emptied gun in hand, or "Remove
///     Attachments", takes them off again.
/// </summary>
public sealed class VgGunPartsSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedWieldableSystem _wieldable = default!;
    [Dependency] private VgWieldSystem _wield = default!;

    private const string MagazineSlot = "gun_magazine";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgGunPartsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgGunPartsComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(ItemSlotsSystem), typeof(SharedGunSystem)]);
        SubscribeLocalEvent<VgGunPartsComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgGunPartsComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgGunPartsComponent, GetVerbsEvent<AlternativeVerb>>(OnGetAltVerbs);
        SubscribeLocalEvent<VgGunPartsComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
        SubscribeLocalEvent<VgGunPartsComponent, VgGunRemoveAttachEvent>(OnRemoveAttach);
        SubscribeLocalEvent<VgGunPartsComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<VgGunPartsComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<VgGunPartsComponent, ItemWieldedEvent>(OnWielded);
        SubscribeLocalEvent<VgGunPartsComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<VgGunPartsComponent, GetItemActionsEvent>(OnGetActions);
        SubscribeLocalEvent<VgGunPartsComponent, VgToggleScopeActionEvent>(OnScopeAction);
        SubscribeLocalEvent<VgGunPartsComponent, VgToggleWieldActionEvent>(OnWieldAction);
    }

    private EntityUid? Part(EntityUid gun, string container)
    {
        return _containers.TryGetContainer(gun, container, out var c) && c.ContainedEntities.Count > 0 ? c.ContainedEntities[0] : null;
    }

    public EntityUid? Silencer(EntityUid gun) => Part(gun, VgGunPartsComponent.SilencerContainer);

    public EntityUid? Scope(EntityUid gun) => Part(gun, VgGunPartsComponent.ScopeContainer);

    private void OnMapInit(Entity<VgGunPartsComponent> gun, ref MapInitEvent args)
    {
        if (TryComp<ItemComponent>(gun, out var item))
            gun.Comp.BaseHeldPrefix = item.HeldPrefix;

        Refresh(gun);
    }

    private void OnInserted(Entity<VgGunPartsComponent> gun, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == MagazineSlot)
            RefreshMagazine(gun);
    }

    private void OnRemoved(Entity<VgGunPartsComponent> gun, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == MagazineSlot)
            RefreshMagazine(gun);
    }

    /// <summary>
    ///     vg13 mag_overlay(): the magazine's own picture, moved to where the gun's magazine well is.
    /// </summary>
    private void RefreshMagazine(Entity<VgGunPartsComponent> gun)
    {
        if (!gun.Comp.MagOverlays || LifeStage(gun) < EntityLifeStage.MapInitialized)
            return;

        var state = string.Empty;
        var offset = Vector2i.Zero;
        if (Part(gun, MagazineSlot) is { } magazine && TryComp<VgGunMagOverlayComponent>(magazine, out var overlay))
        {
            state = overlay.State;
            offset = overlay.Offset;
        }

        _appearance.SetData(gun, VgGunPartVisuals.Magazine, state);
        _appearance.SetData(gun, VgGunPartVisuals.MagazineX, offset.X);
        _appearance.SetData(gun, VgGunPartVisuals.MagazineY, offset.Y);
    }

    /// <summary>
    ///     What the gun is with the parts now on it: quiet or not, its overlays, icon state and in-hand sprite.
    /// </summary>
    private void Refresh(Entity<VgGunPartsComponent> gun)
    {
        var silencer = Silencer(gun);
        var part = CompOrNull<VgGunPartComponent>(silencer);
        gun.Comp.HasSilencer = silencer != null;
        gun.Comp.SilencedShots = gun.Comp.Silenced || silencer != null;
        // vg13 play_firesound(): a loudencer (volume_mult of 1 or less) still has everyone told.
        gun.Comp.Quiet = part != null ? part.VolumeMult > 1 : gun.Comp.Silenced;

        _appearance.SetData(gun, VgGunPartVisuals.Silencer,
            gun.Comp.SilencerOffset != null && part?.MountedState != null ? part.MountedState : string.Empty);
        _appearance.SetData(gun, VgGunPartVisuals.Scope, Scope(gun) != null);
        RefreshMagazine(gun);

        if (gun.Comp.SilencerHeldPrefix != null)
            _item.SetHeldPrefix(gun, silencer != null ? gun.Comp.SilencerHeldPrefix : gun.Comp.BaseHeldPrefix);

        if (HasComp<Content.Shared.Weapons.Ranged.Components.GunComponent>(gun))
            _gun.RefreshModifiers(gun.Owner);
        _gun.VgFirearmRefreshIcon(gun);
    }

    private void OnRefreshModifiers(Entity<VgGunPartsComponent> gun, ref GunRefreshModifiersEvent args)
    {
        // vg13: playsound(user, fire_sound, fire_volume / volume_mult)
        if (Silencer(gun) is not { } silencer || !TryComp<VgGunPartComponent>(silencer, out var part) || part.VolumeMult <= 0 ||
            args.SoundGunshot is not { } sound)
        {
            return;
        }

        var audio = sound.Params.AddVolume(20 * MathF.Log10(1 / part.VolumeMult));
        args.SoundGunshot = sound switch
        {
            SoundPathSpecifier path => new SoundPathSpecifier(path.Path, audio),
            SoundCollectionSpecifier { Collection: { } collection } => new SoundCollectionSpecifier(collection, audio),
            _ => sound,
        };
    }

    private void OnInteractUsing(Entity<VgGunPartsComponent> gun, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var user = args.User;
        if (TryComp<VgGunPartComponent>(args.Used, out var part))
        {
            switch (part.Kind)
            {
                case VgGunPartKind.Silencer when gun.Comp.SilencerFits && !gun.Comp.Silenced && Silencer(gun) == null:
                    args.Handled = true;
                    if (!Attach(gun, user, args.Used, VgGunPartsComponent.SilencerContainer))
                        return;

                    _popup.PopupEntity(Loc.GetString("vg-gun-part-silencer-on", ("part", args.Used), ("gun", gun.Owner)), user, user);
                    _item.SetSize(gun, "Normal");
                    Refresh(gun);
                    return;

                case VgGunPartKind.MagwellKit when Restricted(gun) is { } slot:
                    args.Handled = true;
                    if (!Attach(gun, user, args.Used, VgGunPartsComponent.MagwellContainer))
                        return;

                    _popup.PopupEntity(Loc.GetString("vg-gun-part-magwell-on", ("part", args.Used), ("gun", gun.Owner)), user, user);
                    gun.Comp.MagwellBlacklist = slot.Blacklist;
                    _slots.VgSetBlacklist(slot, null);
                    _item.SetSize(gun, "Normal");
                    return;

                case VgGunPartKind.Scope when gun.Comp.ScopeFits:
                    args.Handled = true;
                    if (Scope(gun) != null || !Attach(gun, user, args.Used, VgGunPartsComponent.ScopeContainer))
                        return;

                    _popup.PopupEntity(Loc.GetString("vg-gun-part-scope-on", ("part", args.Used), ("gun", gun.Owner)), user, user);
                    _actions.AddAction(user, ref gun.Comp.ScopeActionEntity, "VgActionToggleScope", gun);
                    Refresh(gun);
                    return;
            }

            return;
        }

        // vg13: a screwdriver takes the magwell kit out, in pieces.
        if (gun.Comp.MagwellBlacklist != null && _tool.HasQuality(args.Used, "Screwing") &&
            _slots.TryGetSlot(gun.Owner, MagazineSlot, out var magazine))
        {
            args.Handled = true;
            _slots.VgSetBlacklist(magazine, gun.Comp.MagwellBlacklist);
            gun.Comp.MagwellBlacklist = null;
            if (Part(gun, VgGunPartsComponent.MagwellContainer) is { } kit)
                QueueDel(kit);

            _popup.PopupEntity(Loc.GetString("vg-gun-part-magwell-off"), user, user);
        }
    }

    /// <summary>
    ///     The gun's magazine slot, if it refuses some magazines (vg13 mag_type_restricted.len).
    /// </summary>
    private ItemSlot? Restricted(EntityUid gun)
    {
        return _slots.TryGetSlot(gun, MagazineSlot, out var slot) && slot.Blacklist != null ? slot : null;
    }

    private bool Attach(EntityUid gun, EntityUid user, EntityUid part, string id)
    {
        var container = _containers.EnsureContainer<ContainerSlot>(gun, id);
        return _hands.TryDropIntoContainer(user, part, container);
    }

    private void OnExamined(Entity<VgGunPartsComponent> gun, ref ExaminedEvent args)
    {
        if (Silencer(gun) is { } silencer)
            args.PushMarkup(Loc.GetString("vg-gun-part-silencer-examine", ("part", silencer)));

        if (gun.Comp.MagwellBlacklist != null)
            args.PushMarkup(Loc.GetString("vg-gun-part-magwell-examine"));
    }

    private void OnRemoveAttach(Entity<VgGunPartsComponent> gun, ref VgGunRemoveAttachEvent args)
    {
        // vg13 attack_self(): only if(silenced).
        if (Silencer(gun) != null)
            RemoveAttach(gun, args.User);
    }

    /// <summary>
    ///     vg13 RemoveAttach(): the silencer and the telescopic sight come off into the user's hands.
    /// </summary>
    public void RemoveAttach(Entity<VgGunPartsComponent> gun, EntityUid user)
    {
        if (Silencer(gun) is { } silencer)
        {
            _popup.PopupEntity(Loc.GetString("vg-gun-part-silencer-off", ("part", silencer), ("gun", gun.Owner)), user, user);
            _hands.PickupOrDrop(user, silencer);
            // vg13: w_class = W_CLASS_SMALL, whatever the gun was before.
            _item.SetSize(gun, "Small");
        }

        if (Scope(gun) is { } scope)
        {
            _popup.PopupEntity(Loc.GetString("vg-gun-part-scope-off", ("part", scope), ("gun", gun.Owner)), user, user);
            _hands.PickupOrDrop(user, scope);
            gun.Comp.ScopeOn = false;
            if (gun.Comp.ScopeActionEntity is { } action)
            {
                _actions.RemoveAction(action);
                gun.Comp.ScopeActionEntity = null;
            }

            UpdateView(gun, user);
        }

        Refresh(gun);
    }

    private void OnGetVerbs(Entity<VgGunPartsComponent> gun, ref GetVerbsEvent<Verb> args)
    {
        // vg13 "Remove Attachments": set src in usr, and the gun in a hand.
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || !_hands.IsHolding((args.User, args.Hands), gun.Owner, out _) ||
            !gun.Comp.SilencerFits && !gun.Comp.ScopeFits)
        {
            return;
        }

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-gun-part-remove-verb"),
            Act = () => RemoveAttach(gun, user),
        });
    }

    private void OnGetAltVerbs(Entity<VgGunPartsComponent> gun, ref GetVerbsEvent<AlternativeVerb> args)
    {
        // vg13 AltClick(): scoping().
        if (!gun.Comp.ScopeFits || !args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-gun-part-scope-verb"),
            Priority = 3,
            Act = () => ToggleScope(gun, user),
        });
    }

    private void OnGetActions(Entity<VgGunPartsComponent> gun, ref GetItemActionsEvent args)
    {
        // Only in a hand, as vg13's item actions.
        if (args.SlotFlags != null)
            return;

        if (gun.Comp.WieldAction)
            args.AddAction(ref gun.Comp.WieldActionEntity, "VgActionToggleWielding");

        if (Scope(gun) != null)
            args.AddAction(ref gun.Comp.ScopeActionEntity, "VgActionToggleScope");
    }

    private void OnScopeAction(Entity<VgGunPartsComponent> gun, ref VgToggleScopeActionEvent args)
    {
        args.Handled = true;
        ToggleScope(gun, args.Performer);
    }

    private void OnWieldAction(Entity<VgGunPartsComponent> gun, ref VgToggleWieldActionEvent args)
    {
        args.Handled = true;
        if (!TryComp<WieldableComponent>(gun, out var wieldable))
            return;

        // vg13 handing()
        if (wieldable.Wielded)
            _wieldable.TryUnwield((gun.Owner, wieldable), args.Performer);
        else
            _wieldable.TryWield((gun.Owner, wieldable), args.Performer);
    }

    /// <summary>
    ///     vg13 scoping(): the telescopic sight is switched on or off, which only works with the gun wielded.
    /// </summary>
    public void ToggleScope(Entity<VgGunPartsComponent> gun, EntityUid user)
    {
        if (!_hands.IsHolding(user, gun.Owner, out _) || Scope(gun) == null)
            return;

        if (!TryComp<WieldableComponent>(gun, out var wieldable) || !wieldable.Wielded)
        {
            _popup.PopupEntity(Loc.GetString("vg-gun-part-scope-unwielded", ("gun", gun.Owner)), user, user, PopupType.SmallCaution);
            return;
        }

        gun.Comp.ScopeOn = !gun.Comp.ScopeOn;
        UpdateView(gun, user);
    }

    private void UpdateView(Entity<VgGunPartsComponent> gun, EntityUid user)
    {
        if (TryComp<VgWieldComponent>(gun, out var wield))
            _wield.UpdateView((gun.Owner, wield), user, gun.Comp.ScopeOn && Scope(gun) != null);
    }

    private void OnWielded(Entity<VgGunPartsComponent> gun, ref ItemWieldedEvent args)
    {
        // vg13 handing(): scope_toggled = 0
        gun.Comp.ScopeOn = false;
    }

    private void OnUnwielded(Entity<VgGunPartsComponent> gun, ref ItemUnwieldedEvent args)
    {
        gun.Comp.ScopeOn = false;
    }
}
