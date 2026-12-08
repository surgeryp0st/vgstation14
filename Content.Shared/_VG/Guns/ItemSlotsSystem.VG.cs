using Content.Shared.Whitelist;

namespace Content.Shared.Containers.ItemSlots;

public sealed partial class ItemSlotsSystem
{
    /// <summary>
    ///     VG: vg13's magwell expansion kit lifts what a gun's magazine slot refuses, and a screwdriver puts it back.
    /// </summary>
    public void VgSetBlacklist(ItemSlot slot, EntityWhitelist? blacklist)
    {
        slot.Blacklist = blacklist;
    }
}
