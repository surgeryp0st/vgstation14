// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Server._VG.Light;

/// <summary>
///     vg13 /obj/item/device/flashlight/lamp: a desk lamp. With <c>vg.roundstart_lights_on</c> (vg13's
///     ROUNDSTART_LIGHTS_ON) it is lit from the start of the round, which is what lights the middle of Box's bar.
/// </summary>
[RegisterComponent]
public sealed partial class VgDeskLampComponent : Component;
