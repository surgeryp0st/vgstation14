namespace Content.Shared._VG.Chat;

/// <summary>
///     vg13 OnSay(): raised on a speaker for the classes its spoken line's message span gets (speech.message_classes),
///     such as the wacky gene's <c>sans</c>.
/// </summary>
[ByRefEvent]
public record struct VgSpeechClassesEvent()
{
    public HashSet<string> Classes = new();
}
