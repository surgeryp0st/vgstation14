using Content.Shared._VG.Storage;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Robust.Shared.Containers;

namespace Content.Server._VG.Storage;

/// <summary>vg13 smartbox remove_from_storage(): the box is gone with its last item.</summary>
public sealed class VgSmartBoxSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgSmartBoxComponent, EntRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnRemoved(Entity<VgSmartBoxComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != StorageComponent.ContainerId
            || args.Container.ContainedEntities.Count > 0
            || TerminatingOrDeleted(ent)
            // Taken out, not deleted inside it (with the box, or with the map it is on).
            || TerminatingOrDeleted(args.Entity)
            || TerminatingOrDeleted(Transform(ent).ParentUid)
            || MetaData(ent).EntityLifeStage < EntityLifeStage.MapInitialized)
            return;

        _popup.PopupCoordinates(Loc.GetString("vg-smartbox-fizzles", ("box", ent.Owner)), Transform(ent).Coordinates,
            PopupType.Small);
        QueueDel(ent);
    }
}
