using Content.Shared.Chat;

namespace Content.Shared._VG.Chat;

/// <summary>
///     vg13's to_chat() and visible_message() into the chat log, for predicted code: the server sends lines to
///     players, and the client adds the line its own prediction made (once, not again on re-prediction).
/// </summary>
public abstract partial class SharedVgChatLineSystem : EntitySystem
{
    /// <summary>
    ///     vg13 visible_message() range: about the view's half-width.
    /// </summary>
    public const float ViewRange = 10f;

    /// <summary>
    ///     A line to everyone who can see <paramref name="source"/> (in range, not behind a wall), except
    ///     <paramref name="except"/> and <paramref name="alsoExcept"/>. Server only; the client ignores it.
    /// </summary>
    public abstract void ToViewers(EntityUid source, string markup, ChatChannel channel, EntityUid? except = null, EntityUid? alsoExcept = null);

    /// <summary>
    ///     A line to <paramref name="recipient"/> only. On the client, only if that's the local player and this is the
    ///     first time the tick is predicted.
    /// </summary>
    public abstract void ToOne(EntityUid recipient, string markup, ChatChannel channel, EntityUid? source = null);
}
