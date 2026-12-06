using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Disease;

/// <summary>
///     Looks up vg13 item sterility.
/// </summary>
public sealed class VgSterility : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    private readonly Dictionary<string, float?> _cache = new();

    public override void Initialize()
    {
        base.Initialize();
        _proto.PrototypesReloaded += _ => _cache.Clear();
    }

    /// <summary>
    ///     vg13 sterility: an entry for the item or a parent, else 50 for gloves and shoes, 30 for suits, 5 for other
    ///     clothing, and 0 for anything else.
    /// </summary>
    public float Get(EntityUid item)
    {
        if (MetaData(item).EntityPrototype is { } entityProto)
        {
            if (!_cache.TryGetValue(entityProto.ID, out var cached))
            {
                cached = null;
                foreach (var parent in _proto.EnumerateParents<EntityPrototype>(entityProto.ID, includeSelf: true))
                {
                    if (_proto.TryIndex<VgSterilityPrototype>(parent.ID, out var found))
                    {
                        cached = found.Sterility;
                        break;
                    }
                }

                _cache[entityProto.ID] = cached;
            }

            if (cached is { } value)
                return value;
        }

        if (!TryComp<ClothingComponent>(item, out var clothing))
            return 0;

        if ((clothing.Slots & (SlotFlags.GLOVES | SlotFlags.FEET)) != 0)
            return 50;
        if ((clothing.Slots & SlotFlags.OUTERCLOTHING) != 0)
            return 30;
        return 5;
    }
}
