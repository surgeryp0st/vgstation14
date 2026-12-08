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

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgNoRechargeComponent, ItemSlotInsertAttemptEvent>(OnChargerInsertAttempt);
        SubscribeLocalEvent<ChargerComponent, InteractUsingEvent>(OnChargerInteractUsing, before: [typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<VgFirearmComponent, InteractUsingEvent>(OnGunInteractUsing, before: [typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<VgFirearmComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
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

    private bool CellSlot(Entity<VgFirearmComponent> gun, out ItemSlot slot)
    {
        slot = default!;
        return gun.Comp.DetachableCell && TryComp<PowerCellSlotComponent>(gun, out var cell) &&
               _slots.TryGetSlot(gun.Owner, cell.CellSlotId, out slot!);
    }

    private void OnGunInteractUsing(Entity<VgFirearmComponent> gun, ref InteractUsingEvent args)
    {
        // The slot does the swapping; this only says what vg13 says.
        if (args.Handled || !CellSlot(gun, out var slot) || !_slots.CanInsert(gun, slot, args.Used, args.User, true))
            return;

        _popup.PopupClient(Loc.GetString(slot.HasItem ? "vg-gun-cell-swap" : "vg-gun-cell-in", ("gun", gun.Owner)), gun, args.User);
    }

    private void OnGetVerbs(Entity<VgFirearmComponent> gun, ref GetVerbsEvent<Verb> args)
    {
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
