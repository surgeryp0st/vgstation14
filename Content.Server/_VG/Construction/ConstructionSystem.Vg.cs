// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server._VG.Construction;
using Content.Server.Construction.Components;
using Content.Shared._VG.Doors;
using Content.Shared._VG.WallMount;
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

    /// <summary>
    ///     Things vg13 builds and takes apart in code whose SS14 parents still carry a construction graph: the graph
    ///     takes no tool or material steps from them (vg airlocks: <c>VgAirlockAssemblySystem</c>).
    /// </summary>
    private bool VgNoGraph(EntityUid uid)
    {
        return HasComp<VgAirlockComponent>(uid) || HasComp<VgWallTakedownComponent>(uid)
            || HasComp<Content.Shared._VG.Power.VgApcBuildComponent>(uid)
            || HasComp<Content.Shared._VG.WallMount.VgWallBuildComponent>(uid);
    }
}
