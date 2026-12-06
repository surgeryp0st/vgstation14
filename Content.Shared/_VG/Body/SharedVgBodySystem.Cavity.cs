using Robust.Shared.Containers;

namespace Content.Shared._VG.Body;

/// <summary>
///     vg13 organ_external hidden: the item put in a limb's cavity by surgery, held in a container on the body.
/// </summary>
public abstract partial class SharedVgBodySystem
{
    [Dependency] private SharedContainerSystem _cavityContainers = default!;

    private const string CavityContainerPrefix = "vg-cavity-";

    /// <summary>
    ///     vg13 affected.hidden.
    /// </summary>
    public EntityUid? HiddenItem(EntityUid body, VgLimb limb)
    {
        return _cavityContainers.TryGetContainer(body, CavityContainerPrefix + limb.Id, out var container) &&
               container.ContainedEntities.Count > 0
            ? container.ContainedEntities[0]
            : null;
    }

    /// <summary>
    ///     vg13 <c>affected.hidden = tool; tool.forceMove(target)</c>.
    /// </summary>
    public bool Hide(EntityUid body, VgLimb limb, EntityUid item)
    {
        var container = _cavityContainers.EnsureContainer<ContainerSlot>(body, CavityContainerPrefix + limb.Id);
        return _cavityContainers.Insert(item, container);
    }

    /// <summary>
    ///     vg13 taking affected.hidden out: into the surgeon's hands, or onto the floor.
    /// </summary>
    public EntityUid? TakeHidden(EntityUid body, VgLimb limb, EntityUid user)
    {
        if (HiddenItem(body, limb) is not { } item)
            return null;

        _cavityContainers.TryRemoveFromContainer(item);
        _hands.PickupOrDrop(user, item);
        return item;
    }
}
