// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.DragDrop;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;

namespace Content.Shared._VG.Cargo;

/// <summary>
///     Lets a recharge pack be dragged onto a vending machine (vg13's <c>/obj/machinery/vending/MouseDropTo</c>); the
///     server's VgVendomatPackSystem does the refill.
/// </summary>
public sealed class VgVendomatDragSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgVendomatPackComponent, CanDragEvent>(OnCanDrag);
        SubscribeLocalEvent<VgVendomatPackComponent, CanDropDraggedEvent>(OnCanDropDragged);
        SubscribeLocalEvent<VendingMachineComponent, CanDropTargetEvent>(OnCanDropTarget);
    }

    private void OnCanDrag(Entity<VgVendomatPackComponent> ent, ref CanDragEvent args)
    {
        args.Handled = true;
    }

    private void OnCanDropDragged(Entity<VgVendomatPackComponent> ent, ref CanDropDraggedEvent args)
    {
        if (!HasComp<VendingMachineComponent>(args.Target))
            return;
        args.Handled = true;
        args.CanDrop = true;
    }

    private void OnCanDropTarget(Entity<VendingMachineComponent> ent, ref CanDropTargetEvent args)
    {
        if (!HasComp<VgVendomatPackComponent>(args.Dragged))
            return;
        args.Handled = true;
        args.CanDrop = true;
    }
}
