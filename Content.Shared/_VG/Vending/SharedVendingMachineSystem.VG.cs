// VG: vgstation13 port (AGPLv3). A part of the upstream SharedVendingMachineSystem, for vg13's premium (coin) stock,
// which isn't one of SS14's inventories.
using Content.Shared.VendingMachines.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.VendingMachines;

public abstract partial class SharedVendingMachineSystem
{
    /// <summary>Whether the machine can vend now: powered, not broken and not already vending.</summary>
    public bool VgCanVend(Entity<VendingMachineComponent?, VendingMachineEjectComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp1, ref ent.Comp2, false))
            return false;
        return !ent.Comp2.Ejecting && !ent.Comp1.Broken && _receiver.IsPowered(ent.Owner);
    }

    /// <summary>Vends an item that isn't in SS14's inventories (vg13's premium stock), with the usual animation.</summary>
    public bool VgEject(Entity<VendingMachineComponent?, VendingMachineEjectComponent?> ent, EntProtoId item, EntityUid? user)
    {
        if (!Resolve(ent, ref ent.Comp1, ref ent.Comp2, false) || !VgCanVend(ent))
            return false;

        var eject = ent.Comp2!;
        eject.EjectEnd = Timing.CurTime + eject.EjectDelay;
        eject.NextItemToEject = item;
        eject.ThrowNextItem = false;
        Dirty(ent.Owner, eject);
        OnEjectStateChanged((ent.Owner, ent.Comp1), eject);
        Audio.PlayPredicted(eject.SoundVend, ent.Owner, user);
        return true;
    }
}
