using Content.Shared._VG.Glue;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Glue;

/// <summary>
///     vg13 /datum/reagent/glue/reaction_turf(): glue on a floor leaves the glue decal, if there isn't one.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgGlueTileReaction : ITileReaction
{
    [DataField]
    public EntProtoId Decal = "VgGlueDecal";

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero || tile.Tile.IsEmpty ||
            !entityManager.TryGetComponent<MapGridComponent>(tile.GridUid, out var grid))
        {
            return FixedPoint2.Zero;
        }

        var lookup = entityManager.System<EntityLookupSystem>();
        foreach (var uid in lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, 0f))
        {
            if (entityManager.HasComponent<VgGlueDecalComponent>(uid))
                return FixedPoint2.Zero;
        }

        entityManager.SpawnEntity(Decal, entityManager.System<SharedMapSystem>().GridTileToLocal(tile.GridUid, grid, tile.GridIndices));
        return FixedPoint2.Zero;
    }
}
