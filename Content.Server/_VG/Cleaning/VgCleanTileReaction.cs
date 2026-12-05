using Content.Shared._VG.Cleaning;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Server._VG.Cleaning;

/// <summary>
///     vg13 space cleaner reaction_turf(): the mess on the tile is cleaned away.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgCleanTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var lookup = entityManager.System<EntityLookupSystem>();
        foreach (var uid in lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, 0f))
        {
            if (entityManager.HasComponent<VgCleanableComponent>(uid))
                entityManager.QueueDeleteEntity(uid);
        }

        return FixedPoint2.Zero;
    }
}
