// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server.Stack;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Vending;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cargo;

/// <summary>
///     vg13's recharge packs (code/game/machinery/vending.dm <c>MouseDropTo</c> and <c>normal_refill</c>): a pack
///     dragged onto its machine refills every product to what the machine started with.
/// </summary>
public sealed class VgVendomatPackSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedVendingMachineSystem _vending = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly SoundSpecifier Hiss = new SoundPathSpecifier("/Audio/_VG/Machines/hiss.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VendingMachineComponent, DragDropTargetEvent>(OnDragDrop);
        SubscribeLocalEvent<VendingMachineComponent, VgVendomatRefillDoAfterEvent>(OnRefill);
    }

    /// <summary>Whether a pack is meant for a machine: the same vending machine, or one of its aliases or variants.</summary>
    public bool Fits(VgVendomatPackComponent pack, EntityUid machine)
    {
        if (MetaData(machine).EntityPrototype is not { } proto)
            return false;
        var target = pack.Target.Id;
        if (_proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true).Any(p => p.ID == target))
            return true;
        return _proto.HasIndex<EntityPrototype>(target) &&
               _proto.EnumerateParents<EntityPrototype>(target, includeSelf: true).Any(p => p.ID == proto.ID);
    }

    private void OnDragDrop(Entity<VendingMachineComponent> ent, ref DragDropTargetEvent args)
    {
        if (args.Handled || !TryComp<VgVendomatPackComponent>(args.Dragged, out var pack))
            return;
        args.Handled = true;
        TryRefill(ent, args.Dragged, pack, args.User);
    }

    public bool TryRefill(EntityUid machine, EntityUid packUid, VgVendomatPackComponent pack, EntityUid user)
    {
        if (!Transform(machine).Anchored)
        {
            _popup.Self(user, Loc.GetString("vg-vendomat-anchor"), null);
            return false;
        }

        if (!Fits(pack, machine))
        {
            _popup.Self(user, Loc.GetString("vg-vendomat-wrong"), null);
            return false;
        }

        _popup.Self(user, Loc.GetString("vg-vendomat-start"), null);
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, pack.Delay, new VgVendomatRefillDoAfterEvent(),
            machine, machine, packUid)
        {
            BreakOnMove = true,
            DistanceThreshold = 1.5f,
        });
    }

    private void OnRefill(Entity<VendingMachineComponent> ent, ref VgVendomatRefillDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } packUid || !TryComp<VgVendomatPackComponent>(packUid, out var pack))
            return;
        args.Handled = true;
        Refill(ent, packUid, pack);
        _popup.Self(args.User, Loc.GetString("vg-vendomat-done"), null);
    }

    /// <summary>vg13's <c>normal_refill</c>: every product back to its original amount; the pack becomes cardboard.</summary>
    public void Refill(Entity<VendingMachineComponent> ent, EntityUid packUid, VgVendomatPackComponent pack)
    {
        _vending.RestockInventoryFromPrototype(ent, ent.Comp);
        if (TryComp<VgVendingComponent>(ent, out var vg))
        {
            foreach (var (id, amount) in vg.Premium)
                vg.PremiumStock[id] = amount;
        }

        _audio.PlayPvs(Hiss, ent);
        var coords = _transform.GetMoverCoordinates(packUid);
        var cardboard = Spawn(pack.Leftover, coords);
        _stack.SetCount(cardboard, pack.LeftoverAmount);
        QueueDel(packUid);
    }
}
