// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13's view never turns: the camera stays the map's way up (SS14's camera rotate keys do nothing), as vg13's
///     sprites are drawn for it.
/// </summary>
public sealed class VgCameraLockSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        _cfg.OverrideDefault(CCVars.CameraRotationLocked, true);
    }
}
