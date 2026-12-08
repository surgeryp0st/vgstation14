// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Lighting;

/// <summary>
///     vg13's light fixture (/obj/machinery/light) on SS14's <c>PoweredLight</c>: a lit light can't be taken out
///     barehanded, hitting it with something may smash the light, something stuck in an empty socket may shock you, and a
///     fixture may spawn with its light broken. Server-side (VgLightFixtureSystem).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgLightFixtureComponent : Component
{
    /// <summary>vg13 break_chance: percent chance it spawns with its light broken (map.broken_lights).</summary>
    [DataField]
    public float BreakChance = 2f;

    [DataField]
    public SoundSpecifier SmashSound = new SoundPathSpecifier("/Audio/_VG/Effects/Glasshit.ogg");
}

/// <summary>
///     vg13 /obj/item/mounted/frame/light_fixture: used on a wall (or a full window) from the floor next to it, it
///     becomes a light fixture frame on your tile, facing the wall.
/// </summary>
[RegisterComponent]
public sealed partial class VgLightFrameItemComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Frame;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_VG/Machines/click.ogg");
}

[Serializable, Robust.Shared.Serialization.NetSerializable]
public sealed partial class VgLightFrameMountDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
