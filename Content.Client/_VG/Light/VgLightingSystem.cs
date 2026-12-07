// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Light;

/// <summary>Puts up <see cref="VgLightCapOverlay"/> while <c>vg.byond_lighting</c> is on.</summary>
public sealed class VgLightingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private VgLightCapOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new VgLightCapOverlay();
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, VgCCVars.ByondLighting, value => _overlay.Enabled = value, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
