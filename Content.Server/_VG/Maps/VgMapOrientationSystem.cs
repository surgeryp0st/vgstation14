// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.GameTicking;

namespace Content.Server._VG.Maps;

/// <summary>
///     vg13's maps are never turned: its sprites are drawn for one way up (lighting, wall and window joins, directional
///     sprites), and BYOND's view is always the map's. A game map loads unrotated, whatever its prototype's
///     <c>randomRotation</c> says (SS14 turns every map at random by default).
/// </summary>
public sealed class VgMapOrientationSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PreGameMapLoad>(OnPreLoad);
    }

    private void OnPreLoad(PreGameMapLoad ev)
    {
        ev.Rotation = Angle.Zero;
    }
}
