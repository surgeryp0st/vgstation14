using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/igniter (igniter.dm): a floor igniter that, while on and powered, sets its tile alight at
///     1000 K every machinery tick. A click or its ignition switch turns it on or off.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgIgniterComponent : Component
{
    [DataField]
    public string IdTag = "";

    [DataField]
    public bool On = true;

    [ViewVariables]
    public TimeSpan NextTick;
}

/// <summary>
///     vg13 /obj/machinery/sparker, the mounted igniter: its ignition switch makes it spark (at most every 5 s), setting
///     its tile alight. A screwdriver disconnects it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSparkerComponent : Component
{
    [DataField]
    public string IdTag = "";

    [DataField]
    public bool Disabled;

    [ViewVariables]
    public TimeSpan LastSpark = TimeSpan.MinValue;

    [ViewVariables]
    public TimeSpan? FlickEnd;
}

/// <summary>vg13 /obj/machinery/ignition_switch: toggles the igniters and sparks the sparkers with its id_tag.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgIgnitionSwitchComponent : Component
{
    [DataField]
    public string IdTag = "";

    [ViewVariables]
    public TimeSpan? ActiveUntil;
}

[Serializable, NetSerializable]
public enum VgIgniterVisuals : byte
{
    /// <summary>igniter1 or igniter0 (off or unpowered).</summary>
    Lit,
}

[Serializable, NetSerializable]
public enum VgSparkerVisuals : byte
{
    /// <summary>migniter, migniter-p (no power), migniter-d (disconnected), migniter-spark.</summary>
    State,
}

[Serializable, NetSerializable]
public enum VgIgnitionSwitchVisuals : byte
{
    Active,
}
