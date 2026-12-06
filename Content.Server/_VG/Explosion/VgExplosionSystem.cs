using Content.Server.Explosion.EntitySystems;
using Robust.Shared.Map;

namespace Content.Server._VG.Explosion;

/// <summary>
///     vg13 explosion(epicenter, devastation_range, heavy_impact_range, light_impact_range), sized onto SS14's
///     explosion: the whole blast reaches the light range, and it starts hard enough to wreck tiles when there's a
///     devastation range, to break things when there's a heavy one, and only rattles things otherwise. A stand-in
///     until vg13's explosions are ported.
/// </summary>
public sealed class VgExplosionSystem : EntitySystem
{
    [Dependency] private ExplosionSystem _explosion = default!;

    public void Explode(MapCoordinates epicenter, int devastation, int heavy, int light, EntityUid? cause)
    {
        var radius = Math.Max(devastation, Math.Max(heavy, light));
        if (radius <= 0)
            return;

        var max = devastation > 0 ? 60f : heavy > 0 ? 30f : 10f;
        var slope = max / (radius + 1);
        var total = _explosion.RadiusToIntensity(radius, slope, max);
        _explosion.QueueExplosion(epicenter, ExplosionSystem.DefaultExplosionPrototypeId, total, slope, max, cause);
    }
}
