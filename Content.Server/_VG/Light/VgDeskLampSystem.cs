// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.Light.EntitySystems;
using Content.Shared._VG.CCVar;
using Content.Shared.Light.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;

namespace Content.Server._VG.Light;

/// <summary>
///     vg13 gameticker.dm: with ROUNDSTART_LIGHTS_ON every desk lamp is switched on as the round starts (without it
///     vg13 lights only the lamps of departments someone spawned in; that half isn't ported).
/// </summary>
public sealed class VgDeskLampSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private HandheldLightSystem _handheld = default!;
    [Dependency] private PointLightSystem _lights = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDeskLampComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgDeskLampComponent> ent, ref MapInitEvent args)
    {
        if (!_cfg.GetCVar(VgCCVars.RoundstartLightsOn) || !TryComp<HandheldLightComponent>(ent, out var handheld))
            return;

        // Not TurnOn(): nobody is switching it, so no click and nobody to tell about its cell.
        if (_lights.TryGetLight(ent, out var light))
            _lights.SetEnabled(ent, true, light);
        _handheld.SetActivated(ent, true, handheld, false);
    }
}
