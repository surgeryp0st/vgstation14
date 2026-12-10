// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Construction;
using Content.Server.Construction.Components;
using Content.Shared._VG.Construction;
using Content.Shared.Construction.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    /// <summary>
    ///     SS14's machine and computer graphs turn a wrecked machine or computer into its frame, which is vg13's frame
    ///     now and has no graph to carry on: <see cref="VgFrameSystem"/> makes it instead, as vg13 does when one is
    ///     taken apart.
    /// </summary>
    private EntityUid? VgFrameInstead(EntityUid uid, string newEntity)
    {
        if (!ProtoMan.TryIndex<EntityPrototype>(newEntity, out var proto))
            return null;
        var frames = EntityManager.System<VgFrameSystem>();
        if (proto.TryGetComponent<VgMachineFrameComponent>(out _, EntityManager.ComponentFactory) && HasComp<MachineComponent>(uid))
            return frames.MachineToFrame(uid);
        if (proto.TryGetComponent<VgComputerFrameComponent>(out _, EntityManager.ComponentFactory) && HasComp<ComputerComponent>(uid))
            return frames.ComputerToFrame(uid, true);
        return null;
    }
}
