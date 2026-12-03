using Content.Shared.Containers.ItemSlots;

namespace Content.Shared._VG.Atmos;

/// <summary>The vg13 portable pump's holding tank slot, on both sides so inserting a tank predicts.</summary>
public sealed partial class VgPortablePumpSlotSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;

    public const string SlotId = "tank_slot";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPortablePumpComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgPortablePumpComponent, ComponentRemove>(OnRemove);
    }

    private void OnInit(Entity<VgPortablePumpComponent> ent, ref ComponentInit args)
    {
        _slots.AddItemSlot(ent.Owner, SlotId, ent.Comp.TankSlot);
    }

    private void OnRemove(Entity<VgPortablePumpComponent> ent, ref ComponentRemove args)
    {
        _slots.RemoveItemSlot(ent.Owner, ent.Comp.TankSlot);
    }
}
