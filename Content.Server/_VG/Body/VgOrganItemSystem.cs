using System.Linq;
using Content.Shared._VG.Body;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Body;

/// <summary>
///     vg13 /obj/item/organ/internal process(): organs outside a body lose 1-3 health every 2 s and die at 0, unless
///     they're stabilized, robotic, or kept in one of vg13's safe containers.
/// </summary>
public sealed class VgOrganItemSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;

    private static readonly TimeSpan DecayInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     vg13 safe_containers that SS14 has: freezer and medical crates, and freezer closets.
    /// </summary>
    private static readonly string[] SafeContainers = { "CrateFreezer", "CrateMedical", "CrateMedicalSecure", "LockerFreezerBase" };

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgOrganItemComponent>();
        while (query.MoveNext(out var uid, out var organ))
        {
            if (now < organ.NextDecay || organ.Health <= 0 || organ.Stabilized)
                continue;

            organ.NextDecay = now + DecayInterval;
            if (organ.Data is { Robotic: > 0 } || InSafeContainer(uid))
                continue;

            organ.Health -= _random.Next(1, 4);
            if (organ.Health <= 0)
                Die((uid, organ));

            Dirty(uid, organ);
        }
    }

    private bool InSafeContainer(EntityUid uid)
    {
        if (!_container.TryGetContainingContainer((uid, null, null), out var container))
            return false;

        if (MetaData(container.Owner).EntityPrototype is not { } proto)
            return false;

        // Abstract parents too, in case a safe container is ever listed by its base.
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (SafeContainers.Contains(id))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 die().
    /// </summary>
    private void Die(Entity<VgOrganItemComponent> ent)
    {
        ent.Comp.Health = 0;
        _metaData.SetEntityName(ent, Loc.GetString("vg-organ-dead-name", ("name", Name(ent))));
        _appearance.SetData(ent, VgOrganVisuals.Dead, true);
    }
}
