// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Client.Graphics;

namespace Content.Client._VG.Disease;

public sealed class VgPathogenHudSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new VgPathogenHudOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<VgPathogenHudOverlay>();
    }
}
