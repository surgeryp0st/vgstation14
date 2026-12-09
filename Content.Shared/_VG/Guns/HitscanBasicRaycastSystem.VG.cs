using System.Linq;
using Content.Shared._VG.Guns;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Physics;

namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicRaycastSystem
{
    /// <summary>
    ///     VG: a vg13 gun's ray meets only what is on vg13's tiles for the shot (<see cref="VgShotPathSystem"/>), so a
    ///     diagonal ray isn't stopped by walls that only touch a corner of its line.
    /// </summary>
    private IEnumerable<RayCastResults> VgOnPath(EntityUid gun, Robust.Shared.Map.MapCoordinates from,
        System.Numerics.Vector2 direction, IEnumerable<RayCastResults> results)
    {
        var paths = EntityManager.System<VgShotPathSystem>();
        if (!HasComp<Content.Shared._VG.Combat.VgGunComponent>(gun) || paths.Make(from, direction) is not { } path)
            return results;

        return results.Where(r => paths.Meets(path, r.HitEntity)).ToList();
    }

    /// <summary>
    ///     VG: vg13's heat ray (<see cref="VgHitscanPierceComponent"/>). Every mob on the line is hit in turn, and the
    ///     ray is drawn as far as the first thing that stops it. True if this was such a shot.
    /// </summary>
    private bool VgPierce(Entity<HitscanBasicRaycastComponent> ent, ref HitscanTraceEvent args, IEnumerable<RayCastResults> results,
        EntityUid shooter)
    {
        if (!HasComp<VgHitscanPierceComponent>(ent))
            return false;

        var distance = ent.Comp.MaxDistance;
        var hits = new List<EntityUid>();
        foreach (var hit in results.OrderBy(r => r.Distance))
        {
            if (hits.Contains(hit.HitEntity))
                continue;

            hits.Add(hit.HitEntity);
            if (HasComp<MobStateComponent>(hit.HitEntity))
                continue;

            distance = hit.Distance;
            break;
        }

        FireEffects(args.FromCoordinates, distance, args.ShotDirection.ToAngle(), ent.Owner);

        foreach (var hit in hits)
        {
            var data = new HitscanRaycastFiredData
            {
                ShotDirection = args.ShotDirection,
                Gun = args.Gun,
                Hitscan = ent.Owner,
                Shooter = args.Shooter,
                HitEntity = hit,
            };

            var attemptEvent = new AttemptHitscanRaycastFiredEvent { Data = data };
            RaiseLocalEvent(ent, ref attemptEvent);
            if (attemptEvent.Cancelled)
                continue;

            var hitEvent = new HitscanRaycastFiredEvent { Data = data };
            RaiseLocalEvent(ent, ref hitEvent);

            var strikeEvent = new HitscanRaycastStrikeEvent { Data = data };
            RaiseLocalEvent(hit, ref strikeEvent);
        }

        return true;
    }
}
