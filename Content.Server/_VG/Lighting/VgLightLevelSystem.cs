using Robust.Server.GameObjects;
using Robust.Shared.Map;

namespace Content.Server._VG.Lighting;

/// <summary>
///     vg13 turf.get_lumcount(), 0 to 1, for code that needs the light level on the server (nymphs, walking
///     mushrooms). SS14's server has no light map, so this sums the enabled point lights in reach, each falling off
///     linearly to its radius, without occlusion.
/// </summary>
public sealed class VgLightLevelSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float MaxReach = 12f;
    private readonly HashSet<Entity<PointLightComponent>> _lights = new();

    public float GetLumcount(EntityUid uid)
    {
        return GetLumcount(_transform.GetMapCoordinates(uid));
    }

    public float GetLumcount(MapCoordinates coords)
    {
        _lights.Clear();
        _lookup.GetEntitiesInRange(coords, MaxReach, _lights);
        var total = 0f;
        foreach (var (uid, light) in _lights)
        {
            if (!light.Enabled || light.Radius <= 0)
                continue;
            var pos = _transform.GetMapCoordinates(uid);
            if (pos.MapId != coords.MapId)
                continue;
            var distance = (pos.Position + light.Offset - coords.Position).Length();
            if (distance >= light.Radius)
                continue;
            total += light.Energy * (1f - distance / light.Radius);
        }

        return Math.Clamp(total, 0f, 1f);
    }
}
