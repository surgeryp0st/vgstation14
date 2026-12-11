using Robust.Shared.Serialization;

namespace Content.Shared._VG.VGUI;

[Serializable, NetSerializable]
public enum VgUiKey : byte
{
    Key,
}

/// <summary>
/// The vg13 UI a window looks like, set by the template's <c>&lt;theme name="..."/&gt;</c>: NanoUI,
/// a browse() page (/datum/browser) or tgui.
/// </summary>
public enum VgUiTheme : byte
{
    Nano,
    Browser,
    Tgui,
}

/// <summary>vg13's NanoUI status (the title bar's light).</summary>
[Serializable, NetSerializable]
public enum VgUiStatus : sbyte
{
    /// <summary>Closes the window.</summary>
    Close = -1,

    /// <summary>Red: no updates, nothing works.</summary>
    Disabled = 0,

    /// <summary>Orange: updates, but nothing can be clicked.</summary>
    Update = 1,

    /// <summary>Green: everything works.</summary>
    Interactive = 2,
}

/// <summary>
/// Server to client: what a window shows. The first message after opening carries the whole data
/// (<see cref="Full"/>); later ones carry only what changed.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgUiUpdateMessage : BoundUserInterfaceMessage
{
    public string Template = string.Empty;
    public string Title = string.Empty;
    public int Width;
    public int Height;
    public VgUiStatus Status;
    public VgUiValue? Full;
    public List<VgUiPatch>? Patches;

    /// <summary>Extra values the template sees as <c>ui.*</c> (user name and so on).</summary>
    public string User = string.Empty;
}

/// <summary>Client to server: the window opened and wants its data.</summary>
[Serializable, NetSerializable]
public sealed class VgUiRequestMessage : BoundUserInterfaceMessage;

/// <summary>Client to server: an input was used, like a vg13 Topic() link.</summary>
[Serializable, NetSerializable]
public sealed class VgUiActionMessage(string action, Dictionary<string, string> args) : BoundUserInterfaceMessage
{
    public string Action = action;
    public Dictionary<string, string> Args = args;
}
