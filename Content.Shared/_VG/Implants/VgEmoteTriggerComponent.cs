namespace Content.Shared._VG.Implants;

/// <summary>
///     vg13 implant trigger(emote): an implant that goes off when its host does an emote (<c>*pale</c>, <c>*deathgasp</c>).
///     Going off is an SS14 trigger, so SS14's trigger effects (uncuff, gib, explode) work with it.
/// </summary>
[RegisterComponent]
public sealed partial class VgEmoteTriggerComponent : Component
{
    [DataField]
    public string Emote = "deathgasp";

    /// <summary>
    ///     vg13 freedom implant New(): a random one of <see cref="VgEmotes.Activation"/>.
    /// </summary>
    [DataField]
    public bool RandomEmote;

    /// <summary>
    ///     vg13 compressed matter and uplink implants: whoever implants it picks the emote.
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
    public LocId? HowTo;

    [DataField]
    public bool TellImplanter;

    /// <summary>
    ///     What the host is told when it goes off.
    /// </summary>
    [DataField]
    public LocId? TriggeredMessage;
}

/// <summary>
///     Raised on a mob that did a vg13 emote, by its key (<c>pale</c>, <c>blink_r</c>, <c>deathgasp</c>).
/// </summary>
[ByRefEvent]
public readonly record struct VgEmoteEvent(string Emote);

/// <summary>
///     vg13 imp.activate(): raised on an implant to set it off directly (a botched removal, a remote).
/// </summary>
[ByRefEvent]
public record struct VgImplantActivateEvent(bool Handled = false);

public static class VgEmotes
{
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
