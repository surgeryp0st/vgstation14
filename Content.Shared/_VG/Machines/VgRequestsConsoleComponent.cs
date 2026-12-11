using Robust.Shared.Serialization;

namespace Content.Shared._VG.Machines;

/// <summary>
///     vg13 /obj/machinery/requests_console (requests_console.dm): a wall terminal named for its department. Departments
///     that take assistance requests, supply requests or anonymous tips (its <see cref="DepartmentType"/>) are listed on
///     every other console; a message (normal or high priority, optionally verified with an ID and stamped) goes to every
///     console of that department, which lights up and beeps three times. Announcement consoles let someone with an
///     authorised ID send a station-wide announcement.
/// </summary>
[RegisterComponent]
public sealed partial class VgRequestsConsoleComponent : Component
{
    [DataField]
    public string Department = "Unknown";

    /// <summary>
    ///     vg13 departmentType: 0 none (can only be replied to), 1 assistance, 2 supplies, 3 info, 4 assistance +
    ///     supplies, 5 assistance + info, 6 supplies + info, 7 all three.
    /// </summary>
    [DataField]
    public int DepartmentType;

    /// <summary>vg13 announcementConsole.</summary>
    [DataField]
    public bool AnnouncementConsole;

    [DataField]
    public bool Silent;

    public readonly List<VgRequestsMessage> Messages = new();

    /// <summary>vg13 newmessagepriority: 0 none, 1 normal, 2 high.</summary>
    public int NewMessagePriority;

    public VgRequestsScreen Screen;

    /// <summary>The ckey of the department being written to.</summary>
    public string Dpt = "";
    public string Message = "";
    public int Priority = -1;
    public string MsgVerified = "";
    public string MsgStamped = "";
    public bool AnnounceAuth;

    /// <summary>Beeps still to play (vg13 plays three a second apart), and whether they're the urgent ones.</summary>
    public int Beeps;
    public bool UrgentBeeps;
    public TimeSpan NextBeep;

    /// <summary>Open message prompts (vg13's input() boxes), per user: a number to tell them apart, the department (or "announcement") and the priority.</summary>
    public readonly Dictionary<EntityUid, (int Id, string To, bool High)> Prompts = new();
    public int PromptCount;
}

/// <summary>A line in a console's message log; <see cref="ReplyTo"/> is the department its link writes back to.</summary>
[Serializable, NetSerializable]
public sealed record VgRequestsMessage(string Html, string? ReplyTo, bool High);

[Serializable, NetSerializable]
public enum VgRequestsScreen : byte
{
    Main = 0,
    Assistance = 1,
    Supplies = 2,
    Information = 3,
    Sent = 6,
    Failed = 7,
    Messages = 8,
    Authentication = 9,
    Announcement = 10,
}

[Serializable, NetSerializable]
public enum VgRequestsConsoleVisuals : byte
{
    State,
}
