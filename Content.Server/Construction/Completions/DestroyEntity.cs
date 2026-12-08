using Content.Shared.Construction;
using JetBrains.Annotations;
using Content.Server.Destructible;

namespace Content.Server.Construction.Completions
{
    [UsedImplicitly]
    [DataDefinition]
    public sealed partial class DestroyEntity : IGraphAction
    {
        public void PerformAction(EntityUid uid, EntityUid? userUid, IEntityManager entityManager)
        {
            // VG: vg13 chairs drop whoever's sitting in them when they're wrenched apart.
            var vgDeconstructed = new Content.Shared._VG.Movement.VgDeconstructedEvent(userUid);
            entityManager.EventBus.RaiseLocalEvent(uid, ref vgDeconstructed);
            entityManager.EntitySysManager.GetEntitySystem<DestructibleSystem>().DestroyEntity(uid);
        }
    }
}
