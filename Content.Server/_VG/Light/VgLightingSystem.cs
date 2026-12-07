// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.CCVar;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;

namespace Content.Server._VG.Light;

/// <summary>
///     vg13's falloff for every light (lighting_source.dm LUM_FALLOFF): brightness drops in a straight line from the
///     light to the end of its range, 1 - distance / range, times its power. SS14's engine has its own curve,
///     (1 - s²)² / (1 + falloff × s) with s = distance / range, and a default falloff of 6.8 that leaves a light at a
///     quarter of its strength a third of the way out. With a falloff of 0.2 that curve stays within 0.09 of vg13's
///     line all the way (the closest any falloff and curve factor get), so a light of vg13's range and power lights
///     what it does in vg13. The client caps the total at fully lit (VgLightCapOverlay), as vg13 does.
/// </summary>
public sealed class VgLightingSystem : EntitySystem
{
    /// <summary>The engine's default (SharedPointLightComponent.Falloff): a light that has it was not given its own.</summary>
    private const float EngineFalloff = 6.8f;

    /// <summary>The falloff whose curve follows vg13's straight line.</summary>
    public const float Falloff = 0.2f;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private PointLightSystem _lights = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PointLightComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<PointLightComponent> ent, ref MapInitEvent args)
    {
        if (_cfg.GetCVar(VgCCVars.ByondLighting) && MathHelper.CloseTo(ent.Comp.Falloff, EngineFalloff))
            _lights.SetFalloff(ent, Falloff, ent.Comp);
    }
}
