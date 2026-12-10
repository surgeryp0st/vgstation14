using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.DoAfter;

/// <summary>
///     The one event behind every timed action started with the server's <c>VgDoAfterSystem.Start</c> (vg13's
///     do_after()). It is in shared code only because SS14 sends a running do-after, event included, to the client
///     for the progress bar; what happens when it ends is a callback the server keeps, which is never sent.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class VgCallbackDoAfterEvent : DoAfterEvent
{
    /// <summary>
    ///     Which action this is: the place in the code that started it, unless the caller named one. Two timed
    ///     actions are the same one (SS14's duplicate rules) only when their keys match.
    /// </summary>
    [DataField]
    public string Key = string.Empty;

    /// <summary>Server only: run when the time is up and nothing interrupted it.</summary>
    [NonSerialized]
    public Action? Done;

    /// <summary>Server only: run when it was interrupted (moved, hands changed, stunned, ...).</summary>
    [NonSerialized]
    public Action? Cancelled;

    public override DoAfterEvent Clone() => this;

    public override bool IsDuplicate(DoAfterEvent other)
    {
        return other is VgCallbackDoAfterEvent callback && callback.Key == Key;
    }
}
