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

    /// <summary>vg13 rgb_upgrade: wired glass inside, so a multitool sets the light's colour, power and range.</summary>
    [DataField]
    public bool RgbUpgrade;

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

    /// <summary>vg13 /obj/item/floor_light_frame: installed into the floor it's used on, not on a wall.</summary>
    [DataField]
    public bool Floor;

    /// <summary>The floor tile it's being installed on.</summary>
    [ViewVariables]
    public Robust.Shared.Map.EntityCoordinates? PendingTile;
}

[Serializable, Robust.Shared.Serialization.NetSerializable]
public sealed partial class VgLightFrameMountDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>vg13 flicker(): the light goes off and on, every 0.5 to 1.5 seconds, this many times.</summary>
[RegisterComponent]
public sealed partial class VgLightFlickerComponent : Component
{
    [DataField]
    public int Remaining;

    [DataField]
    public TimeSpan NextToggle;

    /// <summary>The switch state to go back to.</summary>
    [DataField]
    public bool WasOn = true;
}

/// <summary>vg13 /obj/machinery/light/floor and its frame: one to a tile.</summary>
[RegisterComponent]
public sealed partial class VgFloorLightComponent : Component;

/// <summary>vg13 /obj/item/stack/sheet/glass/glass attackby(): two lengths of cable make a sheet of wired glass.</summary>
[RegisterComponent]
public sealed partial class VgWireableGlassComponent : Component;

/// <summary>vg13 /obj/item/stack/light_w: wirecutters take a sheet back to glass and two lengths of cable.</summary>
[RegisterComponent]
public sealed partial class VgWiredGlassComponent : Component;
