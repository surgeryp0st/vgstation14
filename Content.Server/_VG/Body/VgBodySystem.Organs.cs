using Content.Server.Ghost.Components;
using Content.Shared._VG.Body;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind.Components;
using Content.Shared.Ghost.Components;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;

    /// <summary>
    ///     vg13 remove_internal_organ(): the organ goes into the surgeon's hands. A brain takes its owner's name and
    ///     mind with it (vg13 transfer_identity()).
    /// </summary>
    protected override void OrganRemoved(Entity<VgBodyComponent> ent, VgOrgan organ, EntityUid item, EntityUid? user)
    {
        if (organ.Id == VgOrgans.Brain)
        {
            _metaData.SetEntityName(item, Loc.GetString("vg-organ-brain-name", ("owner", ent.Owner)));
            MoveMind(ent, item);
        }

        if (user != null)
            _hands.PickupOrDrop(user.Value, item);
    }

    /// <summary>
    ///     vg13 brain replaced(): putting a brain in brings its mind back with it.
    /// </summary>
    protected override void OrganInserted(Entity<VgBodyComponent> ent, VgOrgan organ, EntityUid item)
    {
        if (organ.Id == VgOrgans.Brain)
            MoveMind(item, ent);
    }

    private void MoveMind(EntityUid from, EntityUid to)
    {
        if (!_mind.TryGetMind(from, out var mindId, out var mind))
            return;

        EnsureComp<MindContainerComponent>(to);
        if (!HasComp<VgBodyComponent>(to))
            EnsureComp<GhostOnMoveComponent>(to);

        _mind.TransferTo(mindId, to, mind: mind);
    }
}
