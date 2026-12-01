using Content.Client.UserInterface.Systems.Chat.Widgets;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     Adds chat lines to a chat box, stacking repeats the way goonchat does: a line identical to the one before it
///     replaces it, with a "x2", "x3" badge (<see cref="VgRepeatTag"/>). Called from a <c>// VG</c> hook in
///     <see cref="ChatBox"/>'s OnMessageAdded, after the channel filter, so lines in hidden channels don't break a
///     streak.
/// </summary>
/// <remarks>
///     As in Goobstation, a repeat adds the new line first and then removes the old one, which keeps the scroll
///     position steady.
/// </remarks>
public static class VgChatStacking
{
    private sealed class State
    {
        public string? Message;
        public Color Color;
        public int Count;
        public int EntryCount;
    }

    // Per chat box; weak so closed chat boxes don't linger (the client sandbox has no ConditionalWeakTable).
    private static readonly List<(WeakReference<ChatBox> Box, State State)> States = new();

    private static State StateOf(ChatBox box)
    {
        States.RemoveAll(s => !s.Box.TryGetTarget(out _));
        foreach (var (weak, state) in States)
        {
            if (weak.TryGetTarget(out var target) && target == box)
                return state;
        }

        var created = new State();
        States.Add((new WeakReference<ChatBox>(box), created));
        return created;
    }

    public static void AddLine(ChatBox box, OutputPanel contents, string message, Color color)
    {
        var state = StateOf(box);

        // Same text and colour as the last line, which is still the last thing in the panel (a cleared or refilled
        // panel has a different count).
        var repeat = IoCManager.Resolve<IConfigurationManager>().GetCVar(Content.Shared._VG.CCVar.VgCCVars.ChatCombine) &&
                     state.Message == message && state.Color == color && state.EntryCount > 0 &&
                     contents.EntryCount == state.EntryCount;
        state.Count = repeat ? state.Count + 1 : 1;
        state.Message = message;
        state.Color = color;

        var formatted = new FormattedMessage(4);
        formatted.PushColor(color);
        formatted.AddMarkupOrThrow(message);
        if (state.Count > 1)
            formatted.PushTag(new MarkupNode("vgrepeat", new MarkupParameter(state.Count), null), selfClosing: true);
        formatted.Pop();

        contents.AddMessage(VgChatLayout.Fix(VgChatLayout.Restyle(formatted), IoCManager.Resolve<IConfigurationManager>()), tagsAllowed: null);
        if (repeat)
            contents.RemoveEntry(^2);

        state.EntryCount = contents.EntryCount;
    }
}
