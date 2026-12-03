using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Security;

/// <summary>
///     vg13 /obj/machinery/door_timer (brigdoors.dm): a brig cell's timer. At round start it gathers the brig doors,
///     flashers and brig lockers with its id_tag and opens the doors (broken, with the AI's blue screen, if it finds none).
///     Starting it closes the doors and locks the lockers; when the time runs out, or it's stopped, they open and
///     unlock. Its window (brig access) sets the time and sets off the cell's flashers. The screen shows the cell and
///     the time left with vg13's status display characters.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDoorTimerComponent : Component
{
    [DataField]
    public string IdTag = "";

    /// <summary>vg13 timeleft, in seconds.</summary>
    [DataField]
    public float TimeLeft;

    [DataField]
    public bool Timing;

    /// <summary>vg13 BROKEN: nothing with its id_tag was found.</summary>
    [ViewVariables]
    public bool Broken;

    [ViewVariables]
    public List<EntityUid> Doors = new();

    /// <summary>Doors still to open at round start (a door without power yet won't open).</summary>
    [ViewVariables]
    public List<EntityUid> StartOpen = new();

    [ViewVariables]
    public List<EntityUid> Flashers = new();

    [ViewVariables]
    public List<EntityUid> Lockers = new();

    /// <summary>vg13 processes it as a fast object, every half second.</summary>
    [ViewVariables]
    public TimeSpan NextTick;
}

/// <summary>
///     vg13 id_tag on things a door timer controls (brig doors and brig lockers), or the vg13 area of things vg13
///     links by area (morgues and their holosign).
/// </summary>
[RegisterComponent]
public sealed partial class VgIdTagComponent : Component
{
    [DataField]
    public string IdTag = "";
}

[Serializable, NetSerializable]
public enum VgDoorTimerVisuals : byte
{
    /// <summary>The screen: off (string empty), "bsod", or two lines of text separated by a newline.</summary>
    Screen,
}

[Serializable, NetSerializable]
public enum VgDoorTimerUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class VgDoorTimerState(string idTag, bool timing, int timeLeft, List<bool> flashersCharging)
    : BoundUserInterfaceState
{
    public readonly string IdTag = idTag;
    public readonly bool Timing = timing;
    public readonly int TimeLeft = timeLeft;
    public readonly List<bool> FlashersCharging = flashersCharging;
}

/// <summary>vg13 "timing": start (closing the door) or stop (opening it).</summary>
[Serializable, NetSerializable]
public sealed class VgDoorTimerTimingMessage(bool timing) : BoundUserInterfaceMessage
{
    public readonly bool Timing = timing;
}

/// <summary>vg13 "tp": add this many seconds (-60, -1, +1, +60).</summary>
[Serializable, NetSerializable]
public sealed class VgDoorTimerAdjustMessage(int seconds) : BoundUserInterfaceMessage
{
    public readonly int Seconds = seconds;
}

/// <summary>vg13 "fc": set off the cell's flashers.</summary>
[Serializable, NetSerializable]
public sealed class VgDoorTimerFlashMessage : BoundUserInterfaceMessage;
