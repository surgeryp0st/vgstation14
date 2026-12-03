using Robust.Shared.Serialization;

namespace Content.Shared._VG.Doors;

/// <summary>
///     vg13 /obj/machinery/embedded_controller/radio/access_controller (airlock_controllers.dm, airlock_program.dm): a
///     wall console for a pair of airlocks (by their vg13 id_tag), always secure. Cycling to one side closes and bolts
///     the other door, then opens and bolts that one; a door that's open can be shut and bolted, if the other is shut.
/// </summary>
[RegisterComponent]
public sealed partial class VgAccessControllerComponent : Component
{
    [DataField]
    public string IdTag = "";

    [DataField]
    public string ExteriorTag = "";

    [DataField]
    public string InteriorTag = "";
}

/// <summary>
///     vg13 /obj/machinery/access_button (airlock_control.dm): pressing it (with access) sends its command to the
///     controller whose id_tag is its master_tag.
/// </summary>
[RegisterComponent]
public sealed partial class VgAccessButtonComponent : Component
{
    [DataField]
    public string MasterTag = "";

    /// <summary>cycle, cycle_exterior or cycle_interior.</summary>
    [DataField]
    public string Command = "cycle";

    /// <summary>When its access_button_cycle flick ends.</summary>
    public TimeSpan? FlickEnd;
}

[Serializable, NetSerializable]
public enum VgAccessControllerUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum VgAccessMachineVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public sealed class VgAccessControllerState(bool exteriorOpen, bool interiorOpen) : BoundUserInterfaceState
{
    public readonly bool ExteriorOpen = exteriorOpen;
    public readonly bool InteriorOpen = interiorOpen;
}

/// <summary>cycle_ext_door, cycle_int_door, force_ext or force_int, as vg13's console sends them.</summary>
[Serializable, NetSerializable]
public sealed class VgAccessControllerCommandMessage(string command) : BoundUserInterfaceMessage
{
    public readonly string Command = command;
}
