using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.Verbs;
using Robust.Shared.Network;

namespace Content.Shared._VG.Guns;

/// <summary>
///     vg13 energy guns and their power (guns/energy.dm): the ones that don't fit a recharger, and the ones whose cell
///     comes out (detachable_cell: a cell used on the gun slides in or swaps with the one inside, and the "Detach
///     cell" verb takes it out).
/// </summary>
public sealed class VgGunPowerSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private Content.Shared.Weapons.Ranged.Systems.SharedGunSystem _gun = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgNoRechargeComponent, ItemSlotInsertAttemptEvent>(OnChargerInsertAttempt);
        SubscribeLocalEvent<ChargerComponent, InteractUsingEvent>(OnChargerInteractUsing, before: [typeof(ItemSlotsSystem), typeof(Content.Shared.Weapons.Ranged.Systems.SharedGunSystem)]);
        SubscribeLocalEvent<VgFirearmComponent, InteractUsingEvent>(OnGunInteractUsing, before: [typeof(ItemSlotsSystem), typeof(Content.Shared.Weapons.Ranged.Systems.SharedGunSystem)]);
        SubscribeLocalEvent<VgFirearmComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
        SubscribeLocalEvent<VgFirearmComponent, VgHeldItemClickedEvent>(OnHeldClicked);
    }

    private void OnChargerInsertAttempt(Entity<VgNoRechargeComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (HasComp<ChargerComponent>(args.SlotEntity))
            args.Cancelled = true;
    }

    private void OnChargerInteractUsing(Entity<ChargerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<VgNoRechargeComponent>(args.Used, out var no))
            return;

        args.Handled = true;
        _popup.PopupClient(Loc.GetString(no.Reason), ent, args.User);
    }

    private void OnHeldClicked(Entity<VgFirearmComponent> gun, ref VgHeldItemClickedEvent args)
    {
        // vg13 L6 attack_hand(): with the cover open, the magazine comes out.
        if (!args.Handled && _gun.VgFirearmCoverInteract(gun, args.User, null))
            args.Handled = true;
    }

    private bool CellSlot(Entity<VgFirearmComponent> gun, out ItemSlot slot)
    {
        slot = default!;
        return gun.Comp.DetachableCell && TryComp<PowerCellSlotComponent>(gun, out var cell) &&
               _slots.TryGetSlot(gun.Owner, cell.CellSlotId, out slot!);
    }

    private void OnGunInteractUsing(Entity<VgFirearmComponent> gun, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // vg13's Russian revolver takes one round and a spin.
        if (_gun.VgRussianInteract(gun, args.User, args.Used))
        {
            args.Handled = true;
            return;
        }

        // vg13 L6 attackby(): no new magazine with the cover closed.
        if (_gun.VgFirearmCoverInteract(gun, args.User, args.Used))
        {
            args.Handled = true;
            return;
        }

        // The slot does the swapping; this only says what vg13 says.
        if ( !CellSlot(gun, out var slot) || !_slots.CanInsert(gun, slot, args.Used, args.User, true))
            return;

        _popup.PopupClient(Loc.GetString(slot.HasItem ? "vg-gun-cell-swap" : "vg-gun-cell-in", ("gun", gun.Owner)), gun, args.User);
    }

    private void OnGetVerbs(Entity<VgFirearmComponent> gun, ref GetVerbsEvent<Verb> args)
    {
        // vg13 "Remove Ammo / Magazine" on every ballistic gun (set src in range(0): held, or on the user's tile).
        if (args.CanInteract && !HasComp<Content.Shared.Weapons.Ranged.Components.BatteryAmmoProviderComponent>(gun) &&
            !HasComp<Content.Shared.Weapons.Ranged.Components.BasicEntityAmmoProviderComponent>(gun) &&
            (Transform(gun).ParentUid == args.User ||
             Transform(gun).Coordinates.TryDistance(EntityManager, Transform(args.User).Coordinates, out var distance) && distance < 0.5f))
        {
            var remover = args.User;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-gun-remove-magazine-verb"),
                Act = () =>
                {
                    if (_net.IsServer && !_gun.VgFirearmRemoveMag(gun, remover))
                        _popup.PopupEntity(Loc.GetString("vg-gun-no-magazine"), remover, remover);
                },
            });
        }

        if (!args.CanAccess || !args.CanInteract || args.Hands == null || !CellSlot(gun, out var slot) || !slot.HasItem ||
            !_hands.IsHolding((args.User, args.Hands), gun.Owner, out _))
        {
            return;
        }

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-gun-detach-cell"),
            Act = () =>
            {
                if (_slots.TryEjectToHands(gun, slot, user, true) && _net.IsServer)
                    _popup.PopupEntity(Loc.GetString("vg-gun-cell-out", ("gun", gun.Owner)), gun, user);
            },
        });
    }
}
