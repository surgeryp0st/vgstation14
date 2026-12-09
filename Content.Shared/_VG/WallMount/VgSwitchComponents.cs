// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.WallMount;

/// <summary>
///     vg13 /obj/machinery/light_switch (lightswitch.dm): turns every light of its area on or off, and every other switch
///     of the area with it. Server-side.
/// </summary>
[RegisterComponent]
public sealed partial class VgLightSwitchComponent : Component
{
    /// <summary>vg13 on. Lights start on (vg13's example config has ROUNDSTART_LIGHTS_ON).</summary>
    [DataField]
    public bool On = true;
}

[Serializable, NetSerializable]
public enum VgLightSwitchVisuals : byte
{
    /// <summary>A <see cref="VgLightSwitchState"/>.</summary>
    State,
}

[Serializable, NetSerializable]
public enum VgLightSwitchState : byte
{
    Off,
    On,
    Unpowered,
}

/// <summary>
///     vg13 /obj/machinery/door_control (door_control.dm): opens and shuts the blast doors and shutters with its id_tag,
///     or with <see cref="NormalDoorControl"/> works the airlocks with its id_tag in range. Server-side.
/// </summary>
[RegisterComponent]
public sealed partial class VgDoorControlComponent : Component
{
    [DataField]
    public string IdTag = string.Empty;

    /// <summary>vg13 range: how far airlocks (and windoors) it works may be.</summary>
    [DataField]
    public int Range = 10;

    /// <summary>vg13 normaldoorcontrol: works airlocks instead of blast doors.</summary>
    [DataField]
    public bool NormalDoorControl;

    /// <summary>vg13 specialfunctions for airlocks: 1 open/shut, 4 bolts (2 id scan, 8 shock, 16 safeties aren't ported).</summary>
    [DataField]
    public int SpecialFunctions = 1;

    /// <summary>vg13 /mapped/box_armoury: opens and shuts the windoors with its id_tag in range instead.</summary>
    [DataField]
    public bool Windoors;

    /// <summary>When the pressed light goes out (vg13 spawn(15)), or the denied flick ends.</summary>
    public TimeSpan? ResetAt;
}

[Serializable, NetSerializable]
public enum VgDoorControlVisuals : byte
{
    /// <summary>A <see cref="VgDoorControlState"/>.</summary>
    State,
}

[Serializable, NetSerializable]
public enum VgDoorControlState : byte
{
    Idle,
    Pressed,
    Denied,
    Unpowered,
}

/// <summary>
///     A vg13 poster on a map: becomes one of <see cref="Prototypes"/> when the map starts (vg13 poster New() picks its
///     design), keeping where it is drawn on the wall (<see cref="VgPixelOffsetComponent"/>) and its rotation.
/// </summary>
[RegisterComponent]
public sealed partial class VgRandomPosterComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> Prototypes = new();
}
