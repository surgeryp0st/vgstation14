// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Light.Components;

namespace Content.Shared._VG.Lighting;

/// <summary>vg13 fitting: what a light fixture takes, as its messages name it.</summary>
public static class VgLightFitting
{
    public static string LocId(LightBulbType type) => type switch
    {
        LightBulbType.Bulb => "vg-light-fitting-bulb",
        LightBulbType.VgLargeTube => "vg-light-fitting-large-tube",
        _ => "vg-light-fitting-tube",
    };
}
