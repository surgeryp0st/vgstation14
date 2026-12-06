using Robust.Shared.Serialization;

namespace Content.Shared._VG.Doors;

/// <summary>
///     vg13 /obj/machinery/embedded_controller/radio/airlock_controller and advanced_airlock_controller
///     (airlock_controllers.dm, airlock_program.dm): a wall console that cycles an airlock. It reads the chamber (and
///     the inside and outside) sensors, shuts and bolts both doors, has the chamber's vents fill or empty it to the
///     pressure on the far side, then opens the far door. Everything is found by vg13 id_tag.
/// </summary>
[RegisterComponent]
public sealed partial class VgAirlockControllerComponent : Component
{
    [DataField]
    public string IdTag = "";

    [DataField]
    public string ExteriorTag = "";

    [DataField]
    public string InteriorTag = "";

    [DataField]
    public string PumpTag = "";

    [DataField]
    public string ChamberSensorTag = "";

    [DataField]
    public string ExteriorSensorTag = "";

    [DataField]
    public string InteriorSensorTag = "";

    /// <summary>The advanced controller's console: all three pressures, and a purge button.</summary>
    [DataField]
    public bool Advanced;

    /// <summary>vg13 memory["secure"]: doors are bolted whenever they aren't moving. The simple controller starts so.</summary>
    [DataField]
    public bool Secure;

    [ViewVariables]
    public bool Purge;

    [ViewVariables]
    public VgAirlockState State = VgAirlockState.Wait;

    [ViewVariables]
    public VgAirlockTarget Target = VgAirlockTarget.None;

    [ViewVariables]
    public float TargetPressure = 101.325f;

    /// <summary>vg13 memory: the last pressures the sensors reported (an unreported outside is assumed vacuum).</summary>
    [ViewVariables]
    public float ChamberPressure = 101.325f;

    [ViewVariables]
    public float ExternalPressure;

    [ViewVariables]
    public float InternalPressure = 101.325f;

    [ViewVariables]
    public bool Processing;

    public float Accumulator;
}

public enum VgAirlockState : byte
{
    Wait,
    Depressurize,
    Pressurize,
}

public enum VgAirlockTarget : sbyte
{
    None = 0,
    InOpen = -1,
    OutOpen = -2,
}

/// <summary>
///     vg13 /obj/machinery/airlock_sensor (airlock_control.dm): reports its tile's pressure to the controllers (lit
///     red under 0.8 atmospheres) and, pressed, sends its command to the controller whose id_tag is its master_tag.
///     Its own id_tag is a <c>VgIdTag</c>.
/// </summary>
[RegisterComponent]
public sealed partial class VgAirlockSensorComponent : Component
{
    [DataField]
    public string MasterTag = "";

    /// <summary>cycle, cycle_exterior or cycle_interior.</summary>
    [DataField]
    public string Command = "cycle";

    /// <summary>When its airlock_sensor_cycle flick ends.</summary>
    public TimeSpan? FlickEnd;
}

[Serializable, NetSerializable]
public enum VgAirlockControllerUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgAirlockControllerState(
    bool advanced,
    int chamber,
    int external,
    int internalPressure,
    bool exteriorOpen,
    bool interiorOpen,
    bool processing,
    bool purge,
    bool secure) : BoundUserInterfaceState
{
    public readonly bool Advanced = advanced;
    public readonly int Chamber = chamber;
    public readonly int External = external;
    public readonly int Internal = internalPressure;
    public readonly bool ExteriorOpen = exteriorOpen;
    public readonly bool InteriorOpen = interiorOpen;
    public readonly bool Processing = processing;
    public readonly bool Purge = purge;
    public readonly bool Secure = secure;
}

/// <summary>cycle_ext, cycle_int, force_ext, force_int, abort, purge (advanced only) or secure.</summary>
[Serializable, NetSerializable]
public sealed class VgAirlockControllerCommandMessage(string command) : BoundUserInterfaceMessage
{
    public readonly string Command = command;
}
