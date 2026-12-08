using Content.Shared._VG.Cleaning;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 space cleaner reaction_turf(): the mess on the tile is cleaned away. Also vg13 water removing glue
///     (<see cref="Only"/>) and zeta dust cleaning up blood (<see cref="BloodOnly"/>).
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgCleanTileReaction : ITileReaction
{
    /// <summary>
    ///     Only these kinds of mess.
    /// </summary>
    [DataField]
    public List<EntProtoId>? Only;

    /// <summary>
    ///     Only blood (vg13 cleanable/blood and its kinds).
    /// </summary>
    [DataField]
    public bool BloodOnly;

    [DataField]
    public float MinVolume;

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero || reactVolume < MinVolume)
            return FixedPoint2.Zero;

        var lookup = entityManager.System<EntityLookupSystem>();
        foreach (var uid in lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, 0f))
        {
            if (!entityManager.TryGetComponent<VgCleanableComponent>(uid, out var cleanable) || BloodOnly && !cleanable.Blood)
                continue;

            if (Only != null && (entityManager.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID is not { } id ||
                                 !Only.Contains(id)))
            {
                continue;
            }

            entityManager.QueueDeleteEntity(uid);
        }

        return FixedPoint2.Zero;
    }
}
