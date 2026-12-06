using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Storage;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedStorageSystem
{
    [Dependency] private Robust.Shared.Network.INetManager _vgNet = default!;

    /// <summary>
    ///     vg13 storage preattack() with collection_mode (code/game/objects/items/weapons/storage/storage.dm): a bag
    ///     clicked on the floor, or on an item lying on it, takes everything on that tile it can hold, at once. SS14's
    ///     area pickup (a radius and a do-after) is skipped. Server-side: it moves things on the map, which isn't
    ///     predicted (docs/_VG/port-decisions.md).
    /// </summary>
    /// <returns>False: a click on an item that isn't lying on the floor (in a hand, a bag), for SS14's quick insert.</returns>
    private bool VgGather(Entity<StorageComponent> bag, AfterInteractEvent args)
    {
        if (args.Target is { } held && ContainerSystem.IsEntityInContainer(held))
            return false;

        // vg13 gathers from the floor or an item on it; other things clicked (a tray, a table) do nothing here.
        if (args.Target is { } other && !_itemQuery.HasComponent(other))
            return true;

        if (EntityManager.System<Content.Shared._VG.Movement.VgTileMovementSystem>().ServerOnly(args.User))
        {
            args.Handled = true;
            return true;
        }
        if (_vgNet.IsClient)
            return true;

        // vg13: an item that won't fit lets the click carry on (the item is used on, or picked up, as usual).
        if (args.Target is { } clicked && !CanInsert(bag, clicked, out _, bag.Comp))
            return true;

        var turf = EntityManager.System<TurfSystem>();
        var location = args.Target is { } target ? Transform(target).Coordinates : args.ClickLocation;
        if (!turf.TryGetTileRef(location, out var tile))
            return true;

        _entSet.Clear();
        turf.GetEntitiesInTile(location, _entSet, LookupFlags.Dynamic | LookupFlags.Sundries);
        var success = false;
        var failure = false;
        foreach (var entity in _entSet)
        {
            if (entity == args.User
                || !_itemQuery.TryGetComponent(entity, out var item)
                || ContainerSystem.IsEntityInContainer(entity)
                || Transform(entity).Anchored
                || !turf.TryGetTileRef(Transform(entity).Coordinates, out var onTile)
                || onTile.Value.GridIndices != tile.Value.GridIndices)
                continue;

            if (!CanInsert(bag, entity, out _, bag.Comp, item) || !Insert(bag, entity, out _, args.User, bag.Comp, playSound: false))
            {
                failure = true;
                continue;
            }
            success = true;
        }

        args.Handled = true;
        if (success && !_tag.HasTag(args.User, bag.Comp.SilentStorageUserTag))
            Audio.PlayPvs(bag.Comp.StorageInsertSound, bag, _audioParams);
        _popupSystem.PopupEntity(Loc.GetString(success && !failure ? "vg-storage-gather-all"
            : success ? "vg-storage-gather-some" : "vg-storage-gather-none", ("bag", bag.Owner)), args.User, args.User);
        return true;
    }
}
