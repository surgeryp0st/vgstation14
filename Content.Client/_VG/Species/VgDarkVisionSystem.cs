using Content.Shared._VG.Body;
using Content.Shared._VG.Species;
using Robust.Client.Player;
using Robust.Shared.Map.Components;

namespace Content.Client._VG.Species;

/// <summary>
///     vg13 dark vision (eyes update_perception() and the dark plane): eyes that see in the dark add light over the whole
///     view, which here means raising the local player's map ambient light by the eyes' alpha on top of what the server
///     sets. Client-side, for the player's own eyes only.
/// </summary>
public sealed class VgDarkVisionSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly VgSpeciesSystem _species = default!;

    private EntityUid? _map;
    private Color _base;
    private Color _written;

    public override void Shutdown()
    {
        base.Shutdown();
        Restore();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var local = _player.LocalEntity;
        var map = local is { } uid ? Transform(uid).MapUid : null;
        if (map != _map)
        {
            Restore();
            _map = map;
            if (map is { } newMap)
            {
                _base = CompOrNull<MapLightComponent>(newMap)?.AmbientLightColor ?? MapLightComponent.DefaultColor;
                _written = _base;
            }
        }

        if (_map is not { } mapUid || local is not { } mob)
            return;

        var alpha = DarkVision(mob);
        if (alpha <= 0 && !HasComp<MapLightComponent>(mapUid))
            return;

        var light = EnsureComp<MapLightComponent>(mapUid);

        // Anything we didn't write came from the server.
        if (light.AmbientLightColor != _written)
            _base = light.AmbientLightColor;

        // vg13 adds the dark plane on the lighting plane in display colours; the light buffer here is linear.
        var add = Color.FromSrgb(new Color(alpha / 255f, alpha / 255f, alpha / 255f));
        _written = new Color(
            MathF.Min(1, _base.R + add.R),
            MathF.Min(1, _base.G + add.G),
            MathF.Min(1, _base.B + add.B),
            _base.A);
        light.AmbientLightColor = _written;
    }

    /// <summary>
    ///     The dark-vision alpha of the mob's eyes, if it has working ones.
    /// </summary>
    private float DarkVision(EntityUid mob)
    {
        if (_species.Get(mob) is not { } species || species.DarkVision <= 0)
            return 0;

        if (TryComp<VgBodyComponent>(mob, out var body) &&
            (!body.Organs.TryGetValue(VgOrgans.Eyes, out var eyes) || eyes.IsBroken))
        {
            return 0;
        }

        return species.DarkVision;
    }

    private void Restore()
    {
        if (_map is { } map && TryComp<MapLightComponent>(map, out var light) && light.AmbientLightColor == _written)
            light.AmbientLightColor = _base;

        _map = null;
    }
}
