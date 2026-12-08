// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Areas;
using Content.Server.Power.Components;

namespace Content.Server.Power.EntitySystems;

/// <summary>
///     vg13's area power: on a grid that knows vg13's areas (a converted map), a machine takes its power from the APC
///     of its area, wherever in the area it stands, and from nothing else. There are no cables from the APC to its
///     machines.
/// </summary>
public sealed partial class ExtensionCableSystem
{
    [Dependency] private VgAreaSystem _vgAreas = default!;

    /// <summary>Whether the thing is on a grid with vg13 areas, and which area it is in (null: none).</summary>
    private bool VgOnAreaGrid(EntityUid uid, out VgArea? area)
    {
        area = null;
        if (Transform(uid).GridUid is not { } grid || !HasComp<VgAreaMapComponent>(grid))
            return false;
        area = _vgAreas.GetArea(uid);
        return true;
    }

    /// <summary>The APC of the receiver's area, if it can be connected to.</summary>
    private Entity<ExtensionCableProviderComponent>? VgAreaProvider(EntityUid receiver, VgArea? area)
    {
        if (area == null)
            return null;
        var grid = Transform(receiver).GridUid;
        var query = EntityQueryEnumerator<ApcComponent, ExtensionCableProviderComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var provider, out var xform))
        {
            if (!provider.Connectable || xform.GridUid != grid || uid == receiver)
                continue;
            if (EntityManager.IsQueuedForDeletion(uid) || MetaData(uid).EntityLifeStage > EntityLifeStage.MapInitialized)
                continue;
            if (_vgAreas.GetArea(uid) == area)
                return (uid, provider);
        }
        return null;
    }

    /// <summary>The unconnected machines in the APC's area.</summary>
    private IEnumerable<Entity<ExtensionCableReceiverComponent>> VgAreaReceivers(EntityUid owner, VgArea? area)
    {
        if (area == null || !HasComp<ApcComponent>(owner))
            yield break;
        var grid = Transform(owner).GridUid;
        var query = EntityQueryEnumerator<ExtensionCableReceiverComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var receiver, out var xform))
        {
            if (uid == owner || xform.GridUid != grid || !receiver.Connectable || receiver.Provider != null)
                continue;
            if (EntityManager.IsQueuedForDeletion(uid) || MetaData(uid).EntityLifeStage > EntityLifeStage.MapInitialized)
                continue;
            if (_vgAreas.GetArea(uid) == area)
                yield return (uid, receiver);
        }
    }
}
