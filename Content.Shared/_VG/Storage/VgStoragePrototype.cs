using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13's storage numbers (code/game/objects/items/weapons/storage) for the entity prototype of the same id. Children
///     without an entry of their own take their nearest listed parent's; storages with none take vg13's defaults.
/// </summary>
[Prototype]
public sealed partial class VgStoragePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     vg13 w_class of the container itself (storage.dm: medium), in place of SS14's item size: SS14 makes boxes
    ///     large, vg13 medium, so they go in backpacks.
    /// </summary>
    [DataField]
    public int WClass = VgStorageSystem.Medium;

    /// <summary>vg13 fits_max_w_class: the biggest item size it takes (1 tiny to 5 huge).</summary>
    [DataField]
    public int FitsMaxWClass = VgStorageSystem.Small;

    /// <summary>vg13 max_combined_w_class: what the sizes of everything in it may add up to.</summary>
    [DataField]
    public int MaxCombinedWClass = 14;

    /// <summary>
    ///     vg13 display_contents_with_number: things of the same kind share a box, with how many (stacks counted by
    ///     amount) written on it.
    /// </summary>
    [DataField]
    public bool DisplayContentsWithNumber;

    /// <summary>vg13 storage_slots: how many things it holds; 0 for no limit but the sizes.</summary>
    [DataField]
    public int StorageSlots;

    /// <summary>vg13 allow_quick_empty (bags): used in hand, it empties onto your tile.</summary>
    [DataField]
    public bool QuickEmpty;
}
