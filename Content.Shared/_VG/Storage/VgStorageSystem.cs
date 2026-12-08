using Content.Shared._VG.CCVar;
using Content.Shared.Item;
using Content.Shared.Storage;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Storage;

/// <summary>
///     vg13 storage (storage.dm can_be_inserted()) on SS14's storage: what fits is decided by vg13's item sizes, the
///     biggest size a container takes, the total size it holds and its slots, not by SS14's grid. A storage using vg13's
///     rules gets a grid too big to ever be the limit, so the rest of SS14's storage (inserting, taking out, stacks)
///     still works; the client shows it as vg13's row of boxes. <see cref="VgCCVars.Storage"/> off keeps SS14's.
/// </summary>
public sealed class VgStorageSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public const int Tiny = 1;
    public const int Small = 2;
    public const int Medium = 3;
    public const int Large = 4;
    public const int Huge = 5;
    public const int Giant = 20;

    /// <summary>Wide and tall enough that SS14's grid never refuses what vg13's rules let in.</summary>
    private static readonly Box2i VgGrid = new(0, 0, 39, 39);

    private readonly Dictionary<string, VgStoragePrototype?> _cache = new();
    private static readonly VgStoragePrototype Defaults = new();

    public override void Initialize()
    {
        base.Initialize();
        _proto.PrototypesReloaded += _ => _cache.Clear();
    }

    /// <summary>Called as SS14's storage starts up (a `// VG` line in SharedStorageSystem), before its grid is used.</summary>
    public void SetGrid(StorageComponent storage)
    {
        if (!Enabled)
            return;
        storage.Grid.Clear();
        storage.Grid.Add(VgGrid);
    }

    public bool Enabled => _cfg.GetCVar(VgCCVars.Storage);

    private int _spawning;

    /// <summary>
    ///     While this is held, what's put in storage is what it spawns with (fills, starting gear, outfits), which vg13
    ///     puts straight into contents without can_be_inserted(); SS14's rules (its item size limit) decide instead.
    /// </summary>
    public SpawningScope SpawningContents()
    {
        _spawning++;
        return new SpawningScope(this);
    }

    public readonly struct SpawningScope(VgStorageSystem system) : IDisposable
    {
        public void Dispose()
        {
            system._spawning--;
        }
    }

    /// <summary>vg13's numbers for this storage: its prototype's entry, its nearest listed parent's, or vg13's defaults.</summary>
    public VgStoragePrototype Get(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return Defaults;
        if (!_cache.TryGetValue(proto.ID, out var found))
        {
            found = null;
            foreach (var parent in _proto.EnumerateParents<EntityPrototype>(proto.ID, includeSelf: true))
            {
                if (_proto.TryIndex<VgStoragePrototype>(parent.ID, out found))
                    break;
                // A vg13 item made from SS14's dormant original (SS14ClothingBackpackCaptain) is that kind of storage.
                if (parent.ID.StartsWith("SS14") && _proto.TryIndex<VgStoragePrototype>(parent.ID[4..], out found))
                    break;
            }
            _cache[proto.ID] = found;
        }
        return found ?? Defaults;
    }

    /// <summary>vg13 w_class, from SS14's item size.</summary>
    /// <summary>vg13 w_class of this item: a storage's own from its vgStorage entry, otherwise from its SS14 size.</summary>
    public int WClass(EntityUid uid, ItemComponent item)
    {
        return HasComp<StorageComponent>(uid) ? Get(uid).WClass : WClass(item);
    }

    public static int WClass(ItemComponent item)
    {
        return item.Size.Id switch
        {
            "Tiny" => Tiny,
            "Small" => Small,
            "Normal" => Medium,
            "Large" => Large,
            "Huge" => Huge,
            _ => Giant,
        };
    }

    /// <summary>
    ///     vg13 can_be_inserted()'s size, slot and total rules. Null when SS14's rules decide (vg13 storage is off);
    ///     otherwise whether it fits, with SS14's message when it doesn't.
    /// </summary>
    public bool? CanInsert(EntityUid uid, StorageComponent storage, EntityUid insert, ItemComponent item, out string? reason)
    {
        reason = null;
        if (!Enabled || _spawning > 0)
            return null;

        var spec = Get(uid);
        var size = WClass(insert, item);
        if (size > spec.FitsMaxWClass)
        {
            reason = "comp-storage-too-big";
            return false;
        }

        // A storage item doesn't go in a storage item as big as it.
        if (HasComp<StorageComponent>(insert)
            && TryComp<ItemComponent>(uid, out var own)
            && size >= WClass(uid, own))
        {
            reason = "comp-storage-too-big";
            return false;
        }

        if (storage.Container.Contains(insert))
            return true;

        var count = 0;
        var total = 0;
        foreach (var contained in storage.Container.ContainedEntities)
        {
            count++;
            if (TryComp<ItemComponent>(contained, out var containedItem))
                total += WClass(contained, containedItem);
        }
        if (spec.StorageSlots > 0 && count >= spec.StorageSlots || total + size > spec.MaxCombinedWClass)
        {
            reason = "comp-storage-insufficient-capacity";
            return false;
        }

        return true;
    }

    /// <summary>vg13 is_full(): out of slots, or the sizes already add up to the total.</summary>
    public bool IsFull(EntityUid uid, StorageComponent storage)
    {
        var spec = Get(uid);
        var total = 0;
        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (TryComp<ItemComponent>(contained, out var containedItem))
                total += WClass(contained, containedItem);
        }
        return spec.StorageSlots > 0 && storage.Container.ContainedEntities.Count >= spec.StorageSlots
               || total >= spec.MaxCombinedWClass;
    }

    /// <summary>The space left, as vg13's xtra box says it: the biggest size that still fits.</summary>
    public int BiggestFit(EntityUid uid, StorageComponent storage)
    {
        var spec = Get(uid);
        var total = 0;
        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (TryComp<ItemComponent>(contained, out var containedItem))
                total += WClass(contained, containedItem);
        }
        return Math.Min(spec.FitsMaxWClass, spec.MaxCombinedWClass - total);
    }
}
