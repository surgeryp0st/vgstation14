using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Atmos;

/// <summary>
///     vg13 /obj/machinery/mass_driver (mass_driver.dm): when its button fires it, it throws up to twenty loose things on
///     its tile toward the map edge it faces, 150 tiles at a tile a decisecond.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgMassDriverComponent : Component
{
    [DataField]
    public string IdTag = "";

    /// <summary>vg13 power: multiplies range and speed.</summary>
    [DataField]
    public float Power = 1f;

    /// <summary>vg13 drive_range.</summary>
    [DataField]
    public int Range = 150;

    /// <summary>vg13 O_limit: no more than this many things a launch.</summary>
    [DataField]
    public int Limit = 20;

    [ViewVariables]
    public TimeSpan? FlickEnd;
}

/// <summary>
///     vg13 /obj/machinery/driver_button: opens the pod doors with its id_tag, fires the mass drivers 2 s later, and closes
///     the doors 5 s after that.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDriverButtonComponent : Component
{
    [DataField]
    public string IdTag = "";

    /// <summary>vg13 door_delay.</summary>
    [DataField]
    public TimeSpan DoorDelay = TimeSpan.FromSeconds(5);

    [ViewVariables]
    public TimeSpan? DriveAt;

    [ViewVariables]
    public TimeSpan? CloseAt;
}

[Serializable, NetSerializable]
public enum VgMassDriverVisuals : byte
{
    Firing,
}

[Serializable, NetSerializable]
public enum VgDriverButtonVisuals : byte
{
    Active,
}
