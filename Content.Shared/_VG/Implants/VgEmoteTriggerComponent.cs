namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 implant trigger(emote): an implant that goes off when its host does an emote (<c>*pale</c>, <c>*deathgasp</c>).
///     Going off is an SS14 trigger, so SS14's trigger effects (uncuff, gib, explode) work with it.
/// </summary>
[RegisterComponent]
public sealed partial class VgEmoteTriggerComponent : Component
{
    /// <summary>
    ///     The emote that sets it off: a vg13 key (<c>pale</c>, <c>deathgasp</c>) or whatever the implanter typed
    ///     (<c>coughs</c>, matched against <c>*coughs</c>).
    /// </summary>
    [DataField]
    public string Emote = string.Empty;

    /// <summary>
    ///     vg13 freedom implant New(): a random one of <see cref="VgEmotes.Activation"/>.
    /// </summary>
    [DataField]
    public bool RandomEmote;

    /// <summary>
    ///     vg13 compressed matter and uplink implants (and SS14's): whoever implants it types the emote.
    /// </summary>
    [DataField]
    public bool ChooseEmote;

    /// <summary>
    ///     How many more times it works; -1 for no limit.
    /// </summary>
    [DataField]
    public int Uses = -1;

    /// <summary>
    ///     vg13 implanted(): how to set it off, told to the host (or the implanter, with <see cref="TellImplanter"/>).
    ///     Gets <c>$emote</c>.
    /// </summary>
    [DataField]
    public LocId HowTo = "vg-implant-howto";

    [DataField]
    public bool TellImplanter;

    /// <summary>
    ///     Nobody is told how to set it off (vg13 explosive and chem implants: everyone knows <c>*deathgasp</c>).
    /// </summary>
    [DataField]
    public bool Silent;

    /// <summary>
    ///     What the host is told when it goes off.
    /// </summary>
    [DataField]
    public LocId? TriggeredMessage;

    /// <summary>
    ///     The implant's hotbar button while buttons are turned off (<c>vg.implant_buttons</c>): kept off the hotbar,
    ///     still used to set SS14's implants off by emote.
    /// </summary>
    [ViewVariables]
    public EntityUid? HiddenAction;
}

/// <summary>
///     The hotbar button of an implant set off by emote: does what the emote does.
/// </summary>
public sealed partial class VgActivateImplantEvent : Content.Shared.Actions.InstantActionEvent;

/// <summary>
///     Raised on a mob that did an emote: its vg13 key if it is one (<c>pale</c>, <c>blink_r</c>), and what was typed,
///     normalised (<see cref="VgEmotes.Normalize"/>).
/// </summary>
[ByRefEvent]
public readonly record struct VgEmoteEvent(string? Emote, string Typed);

/// <summary>
///     vg13 imp.activate(): raised on an implant to set it off directly (a botched removal, a remote).
/// </summary>
[ByRefEvent]
public record struct VgImplantActivateEvent(bool Handled = false);

public static class VgEmotes
{
    /// <summary>
    ///     An emote as typed, for matching: no leading <c>*</c>, no closing punctuation, lower case, single spaces.
    /// </summary>
    public static string Normalize(string text)
    {
        text = text.Trim().TrimStart('*').Trim().TrimEnd('.', '!', '?', ',').ToLowerInvariant();
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    ///     The emotes vg13 lets you tie an implant to.
    /// </summary>
    public static readonly string[] Activation =
    [
        "blink", "blink_r", "eyebrow", "chuckle", "twitch_s", "frown", "nod", "blush", "giggle", "grin", "groan",
        "shrug", "smile", "pale", "sniff", "whimper", "wink",
    ];

    /// <summary>
    ///     vg13 emote keys you can type (<c>*pale</c>), including third-person ones, to the emote's key.
    ///     <c>deathgasp</c> is SS14's emote and isn't here.
    /// </summary>
    public static readonly Dictionary<string, string> Keys = new()
    {
        ["blink"] = "blink", ["blinks"] = "blink",
        ["blink_r"] = "blink_r",
        ["eyebrow"] = "eyebrow",
        ["chuckle"] = "chuckle", ["chuckles"] = "chuckle",
        ["twitch_s"] = "twitch_s",
        ["frown"] = "frown", ["frowns"] = "frown",
        ["nod"] = "nod", ["nods"] = "nod",
        ["blush"] = "blush", ["blushes"] = "blush",
        ["giggle"] = "giggle", ["giggles"] = "giggle",
        ["grin"] = "grin", ["grins"] = "grin",
        ["groan"] = "groan", ["groans"] = "groan",
        ["shrug"] = "shrug", ["shrugs"] = "shrug",
        ["smile"] = "smile", ["smiles"] = "smile",
        ["pale"] = "pale",
        ["sniff"] = "sniff", ["sniffs"] = "sniff",
        ["whimper"] = "whimper", ["whimpers"] = "whimper",
        ["wink"] = "wink", ["winks"] = "wink",
        ["sigh"] = "sigh", ["sighs"] = "sigh",
    };
}
