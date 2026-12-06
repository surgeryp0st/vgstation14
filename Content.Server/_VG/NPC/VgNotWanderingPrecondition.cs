using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._VG.NPC;

/// <summary>Met unless the NPC wanders as vg13's animals do (<see cref="VgWanderComponent"/>).</summary>
public sealed partial class VgNotWanderingPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entMan = default!;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return !_entMan.HasComponent<VgWanderComponent>(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}
